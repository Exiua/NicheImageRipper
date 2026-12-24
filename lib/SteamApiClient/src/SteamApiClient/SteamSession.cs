using Serilog;
using SteamKit2;
using SteamKit2.Authentication;

namespace SteamApiClient;

/// <summary>
/// Owns the Steam connection: callback pump, authentication, and automatic reconnection. A logon is represented by a
/// single <see cref="TaskCompletionSource"/>; callers await it via <see cref="LoginAsync"/> or
/// <see cref="EnsureLoggedOnAsync"/>, so concurrent callers share one in-flight logon.
/// </summary>
internal sealed class SteamSession : IDisposable
{
    private static readonly ILogger Logger = Log.ForContext<SteamSession>();

    private readonly SteamApiClientOptions _options;
    private readonly CallbackManager _manager;
    private readonly SteamUser _steamUser;
    private readonly CancellationTokenSource _pumpCts = new();
    private readonly Task _pumpTask;
    private readonly Lock _gate = new();

    // All fields below are guarded by _gate
    private TaskCompletionSource? _logonTcs;
    private string _username = "";
    private string _password = "";
    private int _generation;
    private int _reconnectAttempts;
    private bool _usedStoredToken;
    private bool _disposed;

    // Completed while connected; replaced on every disconnect
    private TaskCompletionSource _connectedTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);

    // The credential (password + Steam Guard) sign-in in progress, if any. It outlives individual connections: Steam
    // drops a connection that hasn't logged on within about a minute (TryAnotherCM), which is often less time than
    // the user needs to enter a Steam Guard code, so a reconnect resumes this sign-in instead of starting a new one.
    private Task? _credentialAuth;
    private int _credentialAuthGeneration;

    // Set when Steam rate-limits logons; logons fail fast until then instead of extending the throttle
    private DateTimeOffset _throttledUntil = DateTimeOffset.MinValue;
    private EResult _throttleResult;

    public SteamSession(SteamApiClientOptions options)
    {
        _options = options;
        Client = new SteamClient();
        _manager = new CallbackManager(Client);
        _steamUser = Client.GetHandler<SteamUser>()!;
        Apps = Client.GetHandler<SteamApps>()!;
        UnifiedMessages = Client.GetHandler<SteamUnifiedMessages>()!;
        _manager.Subscribe<SteamClient.ConnectedCallback>(OnConnected);
        _manager.Subscribe<SteamClient.DisconnectedCallback>(OnDisconnected);
        _manager.Subscribe<SteamUser.LoggedOnCallback>(OnLoggedOn);
        _manager.Subscribe<SteamUser.LoggedOffCallback>(OnLoggedOff);
        _pumpTask = Task.Run(() => PumpCallbacks(_pumpCts.Token));
    }

    public SteamClient Client { get; }
    public SteamApps Apps { get; }
    public SteamUnifiedMessages UnifiedMessages { get; }

    private void PumpCallbacks(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                _manager.RunWaitCallbacks(TimeSpan.FromSeconds(1));
            }
            catch (Exception e)
            {
                Logger.Error(e, "Error while pumping Steam callbacks");
            }
        }
    }

    public Task LoginAsync(string username, string password, CancellationToken cancellationToken = default)
    {
        Task logonTask;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_logonTcs is { Task.IsFaulted: false, Task.IsCanceled: false } &&
                string.Equals(_username, username, StringComparison.OrdinalIgnoreCase))
            {
                Logger.Debug("Logon for {Username} already completed or in progress", username);
                return _logonTcs.Task.WaitAsync(cancellationToken);
            }

            if (GetThrottleError() is { } throttled)
            {
                return Task.FromException(throttled);
            }

            Logger.Debug("Logging in as {Username}", username);
            _username = username;
            _password = password;
            logonTask = StartLogon();
        }

        // Connect() tears down any existing connection first; that disconnect is user-initiated and ignored.
        Client.Connect();
        return logonTask.WaitAsync(cancellationToken);
    }

    /// <summary>Waits for the current logon (including an in-progress reconnect) to complete.</summary>
    public Task EnsureLoggedOnAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _logonTcs?.Task.WaitAsync(cancellationToken) ??
                   throw new SteamApiException("Must call LoginAsync before using the Steam session.");
        }
    }

    /// <summary>Drops the current connection and logs on again with the same credentials.</summary>
    public Task ReconnectAsync(CancellationToken cancellationToken = default)
    {
        Task logonTask;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (string.IsNullOrEmpty(_username))
            {
                throw new SteamApiException("Must call LoginAsync before reconnecting.");
            }

            // A reconnect is already underway; share it rather than restarting it
            if (_logonTcs is { Task.IsCompleted: false })
            {
                return _logonTcs.Task.WaitAsync(cancellationToken);
            }

            if (GetThrottleError() is { } throttled)
            {
                return Task.FromException(throttled);
            }

            Logger.Information("Reconnecting to Steam");
            logonTask = StartLogon();
        }

        Client.Connect();
        return logonTask.WaitAsync(cancellationToken);
    }

    public Task LogoutAsync()
    {
        lock (_gate)
        {
            Logger.Information("Logging out");
            _generation++;
            _logonTcs?.TrySetException(new SteamApiException("Logged out before logon completed."));
            _logonTcs = null;
            _username = "";
            _password = "";
        }

        if (Client.SessionID is not null)
        {
            _steamUser.LogOff();
        }

        Client.Disconnect();
        return Task.CompletedTask;
    }

    /// <summary>Replaces the current logon with a new pending one. Must be called while holding <see cref="_gate"/>.</summary>
    private Task StartLogon()
    {
        _generation++;
        _reconnectAttempts = 0;
        _logonTcs?.TrySetException(new SteamApiException("Logon was superseded by a newer logon."));
        _logonTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        return _logonTcs.Task;
    }

    private void CompleteLogon(Exception? error = null)
    {
        lock (_gate)
        {
            if (error is null)
            {
                _reconnectAttempts = 0;
                _logonTcs?.TrySetResult();
            }
            else
            {
                _logonTcs?.TrySetException(error);
            }
        }
    }

    private async void OnConnected(SteamClient.ConnectedCallback callback)
    {
        var generation = -1;
        try
        {
            string username;
            string password;
            bool resuming;
            lock (_gate)
            {
                _connectedTcs.TrySetResult();
                username = _username;
                password = _password;
                generation = _generation;
                resuming = _credentialAuth is { IsCompleted: false } && _credentialAuthGeneration == generation;
            }

            if (string.IsNullOrEmpty(username))
            {
                // Logged out while connecting
                return;
            }

            if (resuming)
            {
                Logger.Information("Connected to Steam; continuing the sign-in already in progress");
                return;
            }

            Logger.Information("Connected to Steam! Logging in {UserName}", username);
            var stored = _options.TokenStore.Load();
            // Stores written before AccountName was tracked have an empty name; trust those for the current user
            var storedMatchesUser = stored is not null && (stored.AccountName.Length == 0 ||
                                                           string.Equals(stored.AccountName, username,
                                                               StringComparison.OrdinalIgnoreCase));
            if (storedMatchesUser && !string.IsNullOrWhiteSpace(stored!.RefreshToken))
            {
                var accountName = stored.AccountName.Length > 0 ? stored.AccountName : username;
                if (stored.AccountName.Length == 0)
                {
                    _options.TokenStore.Save(stored with { AccountName = accountName });
                }

                lock (_gate)
                {
                    _usedStoredToken = true;
                }

                _steamUser.LogOn(new SteamUser.LogOnDetails
                {
                    Username = accountName, AccessToken = stored.RefreshToken, ShouldRememberPassword = true,
                });
                return;
            }

            var guardData = storedMatchesUser ? stored!.GuardData : null;
            Task auth;
            lock (_gate)
            {
                if (generation != _generation)
                {
                    return;
                }

                auth = Task.Run(() => AuthenticateWithCredentialsAsync(username, password, guardData, generation));
                _credentialAuth = auth;
                _credentialAuthGeneration = generation;
            }

            await auth;
        }
        catch (Exception e)
        {
            Logger.Error(e, "Error while authenticating with Steam");
            bool current;
            lock (_gate)
            {
                current = generation == _generation;
            }

            // A sign-in replaced by a newer logon (or a logout) mustn't fail the one that replaced it
            if (current)
            {
                CompleteLogon(e);
            }
        }
    }

    /// <summary>
    /// Signs in with the password and Steam Guard, saves the refresh token, and logs on. Survives the connection being
    /// replaced partway through by resuming the same Steam auth session, so the user isn't asked for another code and
    /// Steam doesn't see another password attempt.
    /// </summary>
    private async Task AuthenticateWithCredentialsAsync(string username, string password, string? guardData,
                                                        int generation)
    {
        lock (_gate)
        {
            if (GetThrottleError() is { } throttled)
            {
                throw throttled;
            }
        }

        var authenticator = new ReplayingAuthenticator(_options.Authenticator);
        CredentialsAuthSession authSession;
        try
        {
            authSession = await Client.Authentication.BeginAuthSessionViaCredentialsAsync(new AuthSessionDetails
            {
                Username = username, Password = password, IsPersistentSession = true,
                GuardData = string.IsNullOrEmpty(guardData) ? null : guardData,
                Authenticator = authenticator,
            });
        }
        catch (AuthenticationException e)
        {
            throw ToLogonError(e);
        }

        Logger.Information("Waiting for Steam Guard confirmation...");
        AuthPollResult pollResponse;
        for (var resumes = 0;; resumes++)
        {
            try
            {
                if (resumes == 0)
                {
                    pollResponse = await authSession.PollingWaitForResultAsync();
                }
                else
                {
                    // The code may have been accepted just before the connection dropped; otherwise send it again
                    pollResponse = await authSession.PollAuthSessionStatusAsync() ?? await ResendCode();
                }

                break;
            }
            catch (AuthenticationException e)
            {
                throw ToLogonError(e);
            }
            catch (Exception e) when (IsConnectionFailure(e) && resumes < _options.MaxReconnectAttempts)
            {
                Logger.Warning(e, "Lost the Steam connection during sign-in; resuming it once reconnected ({Attempt}/{Max})",
                    resumes + 1, _options.MaxReconnectAttempts);
                await WaitForConnectionAsync(generation);
            }
        }

        _options.TokenStore.Save(new SteamStoredLogin
        {
            AccountName = pollResponse.AccountName,
            RefreshToken = pollResponse.RefreshToken,
            GuardData = pollResponse.NewGuardData ?? guardData ?? "",
        });
        Logger.Information("Steam sign-in confirmed; saved the refresh token");

        bool logOnNow;
        lock (_gate)
        {
            if (generation != _generation)
            {
                return;
            }

            // From here a new connection logs on with the saved token, like any other reconnect
            _credentialAuth = null;
            _usedStoredToken = false;
            logOnNow = _connectedTcs.Task.IsCompleted;
        }

        if (logOnNow)
        {
            _steamUser.LogOn(new SteamUser.LogOnDetails
            {
                Username = pollResponse.AccountName, AccessToken = pollResponse.RefreshToken,
                ShouldRememberPassword = true,
            });
        }

        return;

        async Task<AuthPollResult> ResendCode()
        {
            authenticator.ReplayLastCode();
            return await authSession.PollingWaitForResultAsync();
        }
    }

    /// <summary>Waits until connected again, failing if the logon was given up on or replaced meanwhile.</summary>
    private async Task WaitForConnectionAsync(int generation)
    {
        Task connected;
        Task logon;
        lock (_gate)
        {
            if (_disposed || generation != _generation || _logonTcs is null)
            {
                throw new SteamApiException("Logon was superseded by a newer logon.");
            }

            connected = _connectedTcs.Task;
            logon = _logonTcs.Task;
        }

        await Task.WhenAny(connected, logon);
        if (!connected.IsCompleted)
        {
            // Reconnecting failed and the logon was failed with the reason
            await logon;
            throw new SteamApiException("Lost connection to Steam during sign-in.");
        }
    }

    private static bool IsConnectionFailure(Exception e) =>
        e is not (SteamApiException or InvalidOperationException or NotImplementedException or ArgumentException);

    private SteamApiException ToLogonError(AuthenticationException e)
    {
        if (e.Result is EResult.RateLimitExceeded or EResult.AccountLoginDeniedThrottle)
        {
            RecordThrottle(e.Result);
        }

        return new SteamApiException($"Steam login failed: {e.Result}", e.Result, e);
    }

    private void RecordThrottle(EResult result)
    {
        DateTimeOffset until;
        lock (_gate)
        {
            _throttleResult = result;
            _throttledUntil = until = DateTimeOffset.Now + _options.LogonThrottleCooldown;
        }

        Logger.Warning("Steam is rate-limiting logons for this account ({Result}); not trying again until {Until:t}",
            result, until);
    }

    /// <summary>The error to fail a logon with while Steam is throttling us. Must be called while holding <see cref="_gate"/>.</summary>
    private SteamApiException? GetThrottleError() =>
        DateTimeOffset.Now < _throttledUntil
            ? new SteamApiException(
                $"Steam is rate-limiting logons for this account ({_throttleResult}). Not trying again until " +
                $"{_throttledUntil:t}; further attempts before then only extend the block.", _throttleResult)
            : null;

    private void OnLoggedOn(SteamUser.LoggedOnCallback callback)
    {
        if (callback.Result == EResult.TryAnotherCM)
        {
            Logger.Warning("Steam requested another CM; reconnecting...");
            Client.Connect();
            return;
        }

        if (callback.Result == EResult.OK)
        {
            Logger.Information("Successfully logged on!");
            CompleteLogon();
            return;
        }

        bool retryWithCredentials;
        lock (_gate)
        {
            retryWithCredentials = _usedStoredToken;
            _usedStoredToken = false;
        }

        if (retryWithCredentials)
        {
            // The stored refresh token was rejected (expired/revoked); forget it and authenticate from scratch
            Logger.Warning("Stored Steam refresh token was rejected ({Result}); re-authenticating with credentials",
                callback.Result);
            _options.TokenStore.Clear();
            Client.Connect();
            return;
        }

        if (callback.Result is EResult.RateLimitExceeded or EResult.AccountLoginDeniedThrottle)
        {
            RecordThrottle(callback.Result);
        }

        Logger.Error("Unable to logon to Steam: {Result} / {ExtendedResult}", callback.Result,
            callback.ExtendedResult);
        CompleteLogon(new SteamApiException($"Steam login failed: {callback.Result}", callback.Result));
    }

    private void OnDisconnected(SteamClient.DisconnectedCallback callback)
    {
        Logger.Information("Disconnected from Steam (user initiated: {UserInitiated})", callback.UserInitiated);
        lock (_gate)
        {
            if (_connectedTcs.Task.IsCompleted)
            {
                _connectedTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            }
        }

        if (callback.UserInitiated)
        {
            return;
        }

        int generation;
        int attempt;
        lock (_gate)
        {
            if (_disposed || _logonTcs is null)
            {
                return;
            }

            // Session dropped after a successful logon; anything that awaits the logon now waits for the reconnect
            if (_logonTcs.Task.IsCompletedSuccessfully)
            {
                _logonTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            }
            else if (_logonTcs.Task.IsCompleted)
            {
                return;
            }

            generation = _generation;
            attempt = ++_reconnectAttempts;
        }

        if (attempt > _options.MaxReconnectAttempts)
        {
            CompleteLogon(new SteamApiException(
                $"Lost connection to Steam and failed to reconnect after {_options.MaxReconnectAttempts} attempts."));
            return;
        }

        var delay = TimeSpan.FromSeconds(Math.Min(_options.MaxReconnectDelay.TotalSeconds,
            Math.Pow(2, attempt)));
        Logger.Warning("Unexpectedly disconnected; reconnecting in {Delay}s (attempt {Attempt}/{Max})",
            delay.TotalSeconds, attempt, _options.MaxReconnectAttempts);
        _ = Task.Delay(delay).ContinueWith(_ =>
        {
            lock (_gate)
            {
                // Logged out, re-logged in, or disposed in the meantime
                if (_disposed || generation != _generation)
                {
                    return;
                }
            }

            Client.Connect();
        }, TaskScheduler.Default);
    }

    private static void OnLoggedOff(SteamUser.LoggedOffCallback callback)
    {
        Logger.Information("Logged off of Steam: {Result}", callback.Result);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _logonTcs?.TrySetException(new ObjectDisposedException(nameof(SteamSession)));
        }

        Client.Disconnect();
        _pumpCts.Cancel();
        try
        {
            _pumpTask.Wait(TimeSpan.FromSeconds(5));
        }
        catch (AggregateException)
        {
        }

        _pumpCts.Dispose();
    }
}
