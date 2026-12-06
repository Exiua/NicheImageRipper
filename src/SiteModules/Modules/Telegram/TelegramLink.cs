using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;
using System.Web;
using TL;

namespace NicheImageRipper.SiteModules.Modules.Telegram;

public enum TelegramChatKind
{
    /// <summary>A public channel or group, by its @username: <c>https://t.me/&lt;username&gt;</c>.</summary>
    Username,

    /// <summary>A channel or supergroup the account is in, by id: <c>https://t.me/c/&lt;id&gt;</c>.</summary>
    Channel,

    /// <summary>
    ///     A basic (legacy) group the account is in, by id. Telegram has no link for these, so it's our own
    ///     <c>https://t.me/?group=&lt;id&gt;</c>.
    /// </summary>
    Group,

    /// <summary>
    ///     A chat the account is in, by its title, as typed after the <c>telegram</c> keyword. Our own
    ///     <c>https://t.me/?chat=&lt;title&gt;</c>.
    /// </summary>
    Title,
}

/// <summary>
///     A parsed Telegram chat or message link. Message links (<c>https://t.me/c/123/456</c>) are also what each
///     downloaded file's <see cref="NicheImageRipper.Sdk.DataStructures.FileLink"/> points at, since file references
///     expire and the media has to be fetched through its message.
/// </summary>
/// <param name="Kind">How the chat is identified.</param>
/// <param name="Chat">The username, numeric id or title.</param>
/// <param name="MessageId">The message, for a link to a single message.</param>
public sealed partial record TelegramLink(TelegramChatKind Kind, string Chat, int? MessageId = null)
{
    // Paths under t.me that aren't chats (invite links, sticker sets, proxies, ...)
    private static readonly HashSet<string> ReservedPaths = new(StringComparer.OrdinalIgnoreCase)
    {
        "joinchat", "addstickers", "addemoji", "addtheme", "addlist", "share", "proxy", "socks", "iv", "login",
        "invoice", "boost", "setlanguage", "confirmphone", "contact", "m", "giftcode", "bg",
    };

    public long ChatId => Kind is TelegramChatKind.Channel or TelegramChatKind.Group
        ? long.Parse(Chat)
        : throw new InvalidOperationException($"{Kind} links have no chat id");

    /// <summary>The same chat without the message.</summary>
    public TelegramLink ChatLink => this with { MessageId = null };

    public static TelegramLink ForTitle(string title) => new(TelegramChatKind.Title, title.Trim());

    /// <summary>The id link of a chat the account is in.</summary>
    public static TelegramLink ForChat(ChatBase chat) => chat is TL.Chat or ChatForbidden
        ? new TelegramLink(TelegramChatKind.Group, chat.ID.ToString())
        : new TelegramLink(TelegramChatKind.Channel, chat.ID.ToString());

    /// <summary>
    ///     Parses t.me (also telegram.me/telegram.dog) chat and message links, including web preview
    ///     (<c>/s/</c>) and forum topic (<c>/&lt;chat&gt;/&lt;topic&gt;/&lt;message&gt;</c>) forms, and our own
    ///     <c>?group=</c>/<c>?chat=</c> forms. Invite links and other non-chat links aren't chats and don't parse.
    /// </summary>
    public static bool TryParse(string url, [NotNullWhen(true)] out TelegramLink? link)
    {
        link = null;
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") ||
            !HostRegex().IsMatch(uri.Host))
        {
            return false;
        }

        var query = HttpUtility.ParseQueryString(uri.Query);
        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (segments.Count > 0 && segments[0] == "s")
        {
            segments.RemoveAt(0);
        }

        if (segments.Count == 0)
        {
            if (query["group"] is { } group && long.TryParse(group, out var groupId) && groupId > 0)
            {
                var post = ParseMessageId(query["post"]);
                if (post == -1)
                {
                    return false;
                }

                link = new TelegramLink(TelegramChatKind.Group, groupId.ToString(), post);
                return true;
            }

            if (query["chat"] is { } title && !string.IsNullOrWhiteSpace(title))
            {
                link = ForTitle(title);
                return true;
            }

            return false;
        }

        // The message is the last segment: /<chat>/<message> or, in a forum topic, /<chat>/<topic>/<message>
        TelegramChatKind kind;
        string chat;
        List<string> rest;
        if (segments[0] == "c")
        {
            if (segments.Count < 2 || !long.TryParse(segments[1], out var channelId) || channelId <= 0)
            {
                return false;
            }

            (kind, chat, rest) = (TelegramChatKind.Channel, channelId.ToString(), segments[2..]);
        }
        else
        {
            if (ReservedPaths.Contains(segments[0]) || !UsernameRegex().IsMatch(segments[0]))
            {
                return false;
            }

            (kind, chat, rest) = (TelegramChatKind.Username, segments[0].ToLowerInvariant(), segments[1..]);
        }

        if (rest.Count > 2)
        {
            return false;
        }

        var messageId = rest.Count == 0 ? null : ParseMessageId(rest[^1]);
        if (messageId == -1 || (rest.Count == 2 && !int.TryParse(rest[0], out _)))
        {
            return false;
        }

        link = new TelegramLink(kind, chat, messageId);
        return true;
    }

    public static TelegramLink Parse(string url) =>
        TryParse(url, out var link) ? link : throw new FormatException($"Not a Telegram chat or message link: {url}");

    /// <summary>The canonical link, which is also how it's queued and stored in history.</summary>
    public override string ToString()
    {
        var message = MessageId is { } id ? $"/{id}" : "";
        return Kind switch
        {
            TelegramChatKind.Username => $"https://t.me/{Chat}{message}",
            TelegramChatKind.Channel => $"https://t.me/c/{Chat}{message}",
            TelegramChatKind.Group => $"https://t.me/?group={Chat}" + (MessageId is { } post ? $"&post={post}" : ""),
            TelegramChatKind.Title => $"https://t.me/?chat={Uri.EscapeDataString(Chat)}",
            _ => throw new ArgumentOutOfRangeException(nameof(Kind), Kind, null),
        };
    }

    /// <summary>The message id, null when absent, or -1 when it isn't a valid id.</summary>
    private static int? ParseMessageId(string? value) =>
        value is null ? null : int.TryParse(value, out var id) && id > 0 ? id : -1;

    [GeneratedRegex(@"^(?:www\.)?(?:t\.me|telegram\.me|telegram\.dog)$", RegexOptions.IgnoreCase)]
    private static partial Regex HostRegex();

    // Usernames: 4-32 characters, letters, digits and underscores, starting with a letter
    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_]{3,31}$")]
    private static partial Regex UsernameRegex();
}
