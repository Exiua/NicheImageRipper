using FlareSolverrIntegration;
using FlareSolverrIntegration.Payloads;
using FlareSolverrIntegration.Responses;
using NicheImageRipper.Sdk.Exceptions;
using Serilog;

namespace NicheImageRipper.Sdk.Managers;

/// <summary>
///     Shares one FlareSolverr session between everything that needs a site solution. Safe to use from concurrent
///     rips: only one caller creates the session, and deleting it while another caller's request is using it only
///     retires it, so it's deleted once that request finishes and the next request gets a new session.
/// </summary>
public class FlareSolverrManager
{
    public static FlareSolverrManager Instance { get; } = new(Configuration.Config.Instance.FlareSolverrUri);

    private readonly FlareSolverrClient _flareSolverrClient;

    public FlareSolverrManager(string flareSolverrUri) : this(new FlareSolverrClient(flareSolverrUri))
    {
    }

    internal FlareSolverrManager(FlareSolverrClient flareSolverrClient)
    {
        _flareSolverrClient = flareSolverrClient;
    }
    private readonly ILogger _logger = Log.ForContext<FlareSolverrManager>();

    // Held while getting or creating the session, so concurrent callers don't each create one
    private readonly SemaphoreSlim _sessionGate = new(1, 1);

    // Guards _session, the sessions' user counts and _retiring
    private readonly Lock _lock = new();

    private Session? _session;

    // Retired sessions still in use, so listing sessions doesn't adopt one that's about to be deleted
    private readonly HashSet<string> _retiring = [];

    private sealed class Session(string id)
    {
        public string Id { get; } = id;
        public int Users { get; set; }
    }

    private async Task<Session> CreateSession(CancellationToken cancellationToken = default)
    {
        var response = await _flareSolverrClient.CreateSession(cancellationToken: cancellationToken);
        if (response is not SessionCreationResponse sessionCreationResponse)
        {
            throw new FailedToCreateSession();
        }

        return new Session(sessionCreationResponse.Session);
    }

    private async Task<Session> GetOrCreateSession(CancellationToken cancellationToken = default)
    {
        var response = await _flareSolverrClient.ListSessions(cancellationToken: cancellationToken);
        if (response is not SessionListResponse sessionListResponse)
        {
            throw new FailedToListSessionsException();
        }

        string? existing;
        lock (_lock)
        {
            existing = sessionListResponse.Sessions.FirstOrDefault(id => !_retiring.Contains(id));
        }

        return existing is null ? await CreateSession(cancellationToken) : new Session(existing);
    }

    /// <summary>Leases the current session, getting or creating one if there isn't one.</summary>
    private async Task<Session> AcquireSession(CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            if (_session is { } current)
            {
                current.Users++;
                return current;
            }
        }

        await _sessionGate.WaitAsync(cancellationToken);
        try
        {
            lock (_lock)
            {
                // Another caller may have created it while this one waited
                if (_session is { } current)
                {
                    current.Users++;
                    return current;
                }
            }

            var session = await GetOrCreateSession(cancellationToken);
            lock (_lock)
            {
                _session = session;
                session.Users++;
                return session;
            }
        }
        finally
        {
            _sessionGate.Release();
        }
    }

    private async Task ReleaseSession(Session session)
    {
        bool deleteNow;
        lock (_lock)
        {
            session.Users--;
            deleteNow = session.Users == 0 && _retiring.Contains(session.Id);
        }

        if (deleteNow)
        {
            await DeleteRetiredSession(session.Id);
        }
    }

    private async Task DeleteRetiredSession(string sessionId)
    {
        try
        {
            var response = await _flareSolverrClient.DeleteSession(sessionId);
            if (response.Status != "ok")
            {
                _logger.Warning("Failed to delete retired FlareSolverr session {SessionId}", sessionId);
            }
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            _logger.Warning(e, "Failed to delete retired FlareSolverr session {SessionId}", sessionId);
        }
        finally
        {
            lock (_lock)
            {
                _retiring.Remove(sessionId);
            }
        }
    }

    /// <summary>
    ///     Deletes the current session, so the next request starts a new one. If a request is using it, it's deleted
    ///     when that request finishes instead, and <paramref name="suppressException"/> doesn't apply.
    /// </summary>
    public async Task DeleteSession(bool suppressException = false, CancellationToken cancellationToken = default)
    {
        Session session;
        lock (_lock)
        {
            if (_session is null)
            {
                return;
            }

            session = _session;
            _session = null;
            if (session.Users > 0)
            {
                _retiring.Add(session.Id);
                _logger.Debug("FlareSolverr session {SessionId} is in use; deleting it once it's released",
                    session.Id);
                return;
            }
        }

        var response = await _flareSolverrClient.DeleteSession(session.Id, cancellationToken: cancellationToken);
        if (response.Status != "ok" && !suppressException)
        {
            throw new FailedToDeleteSessionException();
        }
    }

    public async Task<Solution> GetSiteSolution(string url, List<Dictionary<string, string>>? cookies = null, CancellationToken cancellationToken = default)
    {
        _logger.Debug("Getting site solution for {Url}", url);
        var session = await AcquireSession(cancellationToken);
        try
        {
            var payload = GetRequestPayload.SetUrl(url).SetSession(session.Id).SetCookies(cookies);
            var response = await _flareSolverrClient.GetRequest(payload, cancellationToken: cancellationToken);
            if (response is not RequestResponse requestResponse)
            {
                throw new FailedToGetSolutionException();
            }

            _logger.Debug("Got site solution");
            return requestResponse.Solution;
        }
        finally
        {
            await ReleaseSession(session);
        }
    }
}
