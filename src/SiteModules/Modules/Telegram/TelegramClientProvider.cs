using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using NicheImageRipper.Sdk.Common.ExtensionMethods;
using NicheImageRipper.Sdk.Configuration;
using NicheImageRipper.Sdk.Exceptions;
using NicheImageRipper.Sdk.Interaction;
using NicheImageRipper.Sdk.Utility;
using Serilog;
using Serilog.Events;
using TL;

namespace NicheImageRipper.SiteModules.Modules.Telegram;

/// <summary>
///     Owns the process's Telegram client, logged in to the account in the <c>telegram</c> site config. The session is
///     kept under AppData <c>Telegram/</c>, so the login code is only asked for the first time (or after Telegram ends
///     the session).
/// </summary>
internal static partial class TelegramClientProvider
{
    // FLOOD_WAITs up to this long are waited out by the client itself; longer ones throw
    private const int FloodRetryThresholdSeconds = 300;
    private const int MaxCachedMedia = 100_000;
    private const string PasswordMessage = "Enter your Telegram two-step verification password.";

    private const string QrCodeMessage =
        "Scan this QR code with the Telegram app on a device that's logged in: Settings > Devices > Link Desktop " +
        "Device. A new code replaces it every 30 seconds or so.";

    private static readonly ILogger Logger = Log.ForContext(typeof(TelegramClientProvider));
    private static readonly SemaphoreSlim ClientLock = new(1, 1);
    private static readonly SemaphoreSlim ChatsLock = new(1, 1);
    private static readonly ConcurrentDictionary<string, ChatBase> ChatsByUsername = new();

    /// <summary>Media found while parsing, by message link, so downloads don't have to fetch each message again.</summary>
    private static readonly ConcurrentDictionary<string, TelegramMedia> MediaCache = new();

    private static WTelegram.Client? _client;
    private static Dictionary<long, ChatBase>? _chats;

    static TelegramClientProvider()
    {
        // The library logs to the console unless told otherwise
        WTelegram.Helpers.Log = LogThroughSerilog;
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Interlocked.Exchange(ref _client, null)?.Dispose();
    }

    private static string SessionPath => Path.Combine(AppData.EnsureDirectory("Telegram"), "WTelegram.session");

    /// <summary>The logged-in client, created (and logged in, asking the user for the login code if needed) on first use.</summary>
    public static async Task<WTelegram.Client> GetClientAsync(CancellationToken cancellationToken = default)
    {
        if (_client is { } existing)
        {
            return existing;
        }

        await ClientLock.WaitAsync(cancellationToken);
        try
        {
            return _client ??= await CreateClientAsync(
                Sdk.Configuration.Config.Instance.GetSiteConfig(TelegramParser.ParserName), cancellationToken);
        }
        finally
        {
            ClientLock.Release();
        }
    }

    /// <summary>
    ///     A short description of the login, without connecting: who the client is logged in as, or whether a saved
    ///     session will be resumed by the next rip.
    /// </summary>
    public static string GetLoginStatus()
    {
        if (_client is { User: { } user })
        {
            return $"Logged in as {Describe(user)}";
        }

        return File.Exists(SessionPath)
            ? "Saved session found; it's resumed by the next rip or login (log out first to switch accounts)"
            : "Not logged in";
    }

    /// <summary>
    ///     Logs in again with <paramref name="config"/> (which may not be saved yet), replacing the current client. A
    ///     saved session that still works is resumed rather than asking again. Rips using the old client fail.
    /// </summary>
    public static async Task<string> LoginAsync(SiteConfig config, CancellationToken cancellationToken = default)
    {
        await ClientLock.WaitAsync(cancellationToken);
        try
        {
            ResetClient();
            _client = await CreateClientAsync(config, cancellationToken);
            return GetLoginStatus();
        }
        finally
        {
            ClientLock.Release();
        }
    }

    /// <summary>
    ///     Logs the session out on Telegram's side if it's connected (it otherwise stays listed under Settings >
    ///     Devices until removed there), then deletes it, so the next rip logs in from scratch.
    /// </summary>
    public static async Task<string> LogoutAsync(CancellationToken cancellationToken = default)
    {
        await ClientLock.WaitAsync(cancellationToken);
        try
        {
            if (_client is { User: not null } client)
            {
                try
                {
                    await client.Auth_LogOut();
                }
                catch (Exception e) when (e is RpcException or IOException)
                {
                    Logger.Warning(e, "Couldn't log the Telegram session out; deleting it anyway");
                }
            }

            ResetClient();
            File.Delete(SessionPath);
            Logger.Information("Logged out of Telegram");
            return GetLoginStatus();
        }
        finally
        {
            ClientLock.Release();
        }
    }

    /// <summary>Drops the client and everything cached through it. Callers hold <see cref="ClientLock"/>.</summary>
    private static void ResetClient()
    {
        Interlocked.Exchange(ref _client, null)?.Dispose();
        _chats = null;
        ChatsByUsername.Clear();
    }

    private static string Describe(User user)
    {
        var name = $"{user.first_name} {user.last_name}".Trim();
        return user.MainUsername is { } username ? $"{name} (@{username})".Trim() : name;
    }

    private static async Task<WTelegram.Client> CreateClientAsync(SiteConfig? config,
                                                                   CancellationToken cancellationToken)
    {
        var settings = SiteSettings.Read<TelegramSettings>(config?.Custom);
        if (settings.ApiId.IsNullOrWhiteSpace() || settings.ApiHash.IsNullOrWhiteSpace())
        {
            throw new ApiKeyRequired(TelegramParser.ParserName);
        }

        var (phone, password) = config?.Login.Deconstruct() ?? (null, null);
        var useQrCode = settings.LoginMethod == TelegramLoginMethod.QrCode;
        if (!useQrCode && phone.IsNullOrWhiteSpace())
        {
            throw new RipperCredentialException(
                "Telegram needs an account: set the telegram site config's login to your phone number, or " +
                "switch its login method to QR code");
        }

        var client = new WTelegram.Client(what => what switch
        {
            "api_id" => settings.ApiId.Trim(),
            "api_hash" => settings.ApiHash.Trim(),
            "session_pathname" => SessionPath,
            // Resuming a QR code login: keep whichever account the saved session is for (-1 = any)
            "user_id" when useQrCode => "-1",
            // Only asked for here by QR code login, after the scan, for accounts with two-step verification. The
            // client asks from a worker thread, so blocking on the prompt doesn't hold up anything else.
            "password" => password.IsNullOrWhiteSpace()
                ? AskAsync(PasswordMessage, true, cancellationToken).GetAwaiter().GetResult()
                : password!,
            _ => null!,
        })
        {
            FloodRetryThreshold = FloodRetryThresholdSeconds,
        };

        try
        {
            if (useQrCode)
            {
                await LoginWithQrCodeAsync(client, cancellationToken);
            }
            else
            {
                await LoginAsync(client, phone!.Trim(), password, cancellationToken);
            }
        }
        catch
        {
            client.Dispose();
            throw;
        }

        return client;
    }

    /// <summary>The channel or group a link points to. Chats by id or title must be ones the account is in.</summary>
    public static async Task<ChatBase> ResolveChatAsync(TelegramLink link, CancellationToken cancellationToken = default)
    {
        var chat = link.Kind switch
        {
            TelegramChatKind.Username => await ResolveUsernameAsync(link.Chat, cancellationToken),
            TelegramChatKind.Title => TelegramChatMatcher.Match(link.Chat,
                (await GetChatsAsync(refresh: false, cancellationToken)).Values),
            _ => await FindJoinedChatAsync(link, cancellationToken),
        };

        if (chat is ChatForbidden or ChannelForbidden)
        {
            throw new RipperException($"No access to Telegram chat \"{chat.Title}\" (left, kicked or banned)");
        }

        return chat;
    }

    public static void CacheMedia(string messageUrl, TelegramMedia media)
    {
        if (MediaCache.Count >= MaxCachedMedia)
        {
            MediaCache.Clear();
        }

        MediaCache[messageUrl] = media;
    }

    /// <summary>
    ///     The media of the message a link points to: the one cached while parsing, or (with
    ///     <paramref name="refresh"/>, e.g. after its file reference expired) fetched again. Null if the message was
    ///     deleted or no longer has media.
    /// </summary>
    public static async Task<TelegramMedia?> GetMediaAsync(TelegramLink messageLink, bool refresh,
                                                           CancellationToken cancellationToken = default)
    {
        var messageId = messageLink.MessageId ?? throw new ArgumentException("Not a message link", nameof(messageLink));
        var url = messageLink.ToString();
        if (!refresh && MediaCache.TryRemove(url, out var cached))
        {
            return cached;
        }

        var chat = await ResolveChatAsync(messageLink.ChatLink, cancellationToken);
        var client = await GetClientAsync(cancellationToken);
        var messages = await client.GetMessages(chat, new InputMessageID { id = messageId });
        var message = messages.Messages.FirstOrDefault(m => m.ID == messageId);
        return message is null ? null : TelegramMedia.From(message, skipStickers: false);
    }

    private static async Task LoginAsync(WTelegram.Client client, string phone, string? password,
                                         CancellationToken cancellationToken)
    {
        var what = await client.Login(phone);
        while (what is not null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Logger.Debug("Telegram login needs {What}", what);
            var answer = what switch
            {
                "verification_code" => await AskAsync(
                    $"Enter the login code Telegram sent for {phone} (check the Telegram app, or SMS).", false,
                    cancellationToken),
                "password" => password.IsNullOrWhiteSpace()
                    ? await AskAsync(PasswordMessage, true, cancellationToken)
                    : password!,
                "name" => throw new RipperCredentialException(
                    $"No Telegram account uses {phone}; sign up in the Telegram app first"),
                _ => throw new RipperCredentialException(
                    $"Telegram login needs {what}, which isn't supported; finish setting up the account in the " +
                    "Telegram app first"),
            };
            what = await client.Login(answer);
        }

        Logger.Information("Logged in to Telegram as {User}", client.User);
    }

    /// <summary>
    ///     Resumes the saved session if it still works, otherwise shows a QR code to scan with the Telegram app (a new
    ///     one each time the last expires) until it's scanned or the user closes it.
    /// </summary>
    private static async Task LoginWithQrCodeAsync(WTelegram.Client client, CancellationToken cancellationToken)
    {
        if (client.UserId != 0)
        {
            try
            {
                await client.LoginUserIfNeeded(null, false);
                Logger.Information("Logged in to Telegram as {User}", client.User);
                return;
            }
            catch (RpcException e)
            {
                Logger.Information("Saved Telegram session no longer works ({Error}), logging in again", e.Message);
            }
        }

        using var loginCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        IQrCodePrompt? prompt = null;
        var cantShow = false;
        var closedRegistration = default(CancellationTokenRegistration);
        try
        {
            // Logs out a session that no longer works (above) before logging in again
            await client.LoginWithQRCode(url =>
            {
                if (prompt is not null)
                {
                    prompt.Update(url);
                    return;
                }

                prompt = UserPrompt.Current.ShowQrCode(QrCodeMessage, url);
                if (prompt is null)
                {
                    cantShow = true;
                    loginCancellation.Cancel();
                    return;
                }

                closedRegistration = prompt.Closed.Register(loginCancellation.Cancel);
            }, logoutFirst: true, ct: loginCancellation.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new RipperCredentialException(cantShow
                ? "Telegram QR code login needs a host that can show the code; log in from the GUI or Tui first"
                : "Telegram QR code login cancelled");
        }
        finally
        {
            await closedRegistration.DisposeAsync();
            prompt?.Dispose();
        }

        Logger.Information("Logged in to Telegram as {User}", client.User);
    }

    private static async Task<string> AskAsync(string message, bool isSecret, CancellationToken cancellationToken)
    {
        return await UserPrompt.Current.AskForInputAsync(message, isSecret, cancellationToken)
               ?? throw new RipperCredentialException(
                   "Telegram login cancelled. (Hosts that can't prompt, like the Service, need a login done from " +
                   "the GUI or Tui first.)");
    }

    private static async Task<ChatBase> ResolveUsernameAsync(string username, CancellationToken cancellationToken)
    {
        if (ChatsByUsername.TryGetValue(username, out var cached))
        {
            return cached;
        }

        var client = await GetClientAsync(cancellationToken);
        Contacts_ResolvedPeer resolved;
        try
        {
            resolved = await client.Contacts_ResolveUsername(username);
        }
        catch (RpcException e) when (e.Message is "USERNAME_NOT_OCCUPIED" or "USERNAME_INVALID")
        {
            throw new RipperException($"No Telegram channel or group is called @{username}", e);
        }

        var chat = resolved.Chat ?? throw new RipperException($"@{username} is a Telegram user, not a channel or group");
        ChatsByUsername[username] = chat;
        return chat;
    }

    private static async Task<ChatBase> FindJoinedChatAsync(TelegramLink link, CancellationToken cancellationToken)
    {
        var id = link.ChatId;
        var wantGroup = link.Kind == TelegramChatKind.Group;
        var chats = await GetChatsAsync(refresh: false, cancellationToken);
        if (!TryFind(chats, out var chat))
        {
            // Joined since the list was fetched?
            chats = await GetChatsAsync(refresh: true, cancellationToken);
            if (!TryFind(chats, out chat))
            {
                throw new RipperException($"Not in a Telegram {(wantGroup ? "group" : "channel")} with id {id}: {link}");
            }
        }

        return chat;

        bool TryFind(Dictionary<long, ChatBase> all, out ChatBase found) =>
            all.TryGetValue(id, out found!) && (found is Chat or ChatForbidden) == wantGroup;
    }

    private static async Task<Dictionary<long, ChatBase>> GetChatsAsync(bool refresh,
                                                                       CancellationToken cancellationToken)
    {
        await ChatsLock.WaitAsync(cancellationToken);
        try
        {
            if (_chats is null || refresh)
            {
                var client = await GetClientAsync(cancellationToken);
                _chats = (await client.Messages_GetAllChats()).chats;
                Logger.Debug("Account is in {Count} Telegram chats", _chats.Count);
            }

            return _chats;
        }
        finally
        {
            ChatsLock.Release();
        }
    }

    private static void LogThroughSerilog(int level, string message)
    {
        // Microsoft.Extensions.Logging levels; the library's Information is connection chatter, so it goes to Debug
        var serilogLevel = level switch
        {
            <= 1 => LogEventLevel.Verbose,
            2 => LogEventLevel.Debug,
            3 => LogEventLevel.Warning,
            _ => LogEventLevel.Error,
        };
        // QR code login logs its login URL, which logs in to the account for whoever opens it
        message = LoginTokenRegex().Replace(message, "tg://login?token=[redacted]");
        Logger.Write(serilogLevel, "WTelegram: {Message:l}", message);
    }

    [GeneratedRegex(@"tg://login\?token=[\w-]+=*")]
    private static partial Regex LoginTokenRegex();
}
