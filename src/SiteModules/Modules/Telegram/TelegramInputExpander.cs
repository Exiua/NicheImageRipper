using System.Text;
using System.Text.RegularExpressions;
using NicheImageRipper.Sdk.SiteParsing;
using Serilog;

namespace NicheImageRipper.SiteModules.Modules.Telegram;

/// <summary>
///     Expands <c>telegram &lt;chats...&gt;</c> into Telegram chat links, for chats that are reached through the
///     logged-in account rather than by a link.
/// </summary>
/// <remarks>
///     Each of these queues one chat:
///     <list type="bullet">
///         <item>Plain words, together: the title of a chat the account is in (<c>telegram My Group</c>).</item>
///         <item>A quoted title, to queue several in one line (<c>telegram "Group A" "Group B"</c>).</item>
///         <item>A username (<c>@channel</c>), a t.me link, or a bot API id (<c>-1001234567890</c>).</item>
///     </list>
///     Titles are matched when the chat is ripped (see <see cref="TelegramChatMatcher"/>), not here, since that needs
///     the account's chat list.
/// </remarks>
public sealed partial class TelegramInputExpander : IQueueInputExpander
{
    private const string Keyword = "telegram";

    private static readonly ILogger Logger = Log.ForContext<TelegramInputExpander>();

    public IReadOnlyList<string>? TryExpand(string input)
    {
        var tokens = Tokenize(input);
        if (tokens.Count == 0 || tokens[0].Quoted ||
            !tokens[0].Text.Equals(Keyword, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (tokens.Count == 1)
        {
            Logger.Warning("Missing argument: telegram <chat title, @username or t.me link>");
            return [];
        }

        var urls = new List<string>();
        var words = new List<string>();
        foreach (var (text, quoted) in tokens.Skip(1))
        {
            if (quoted)
            {
                FlushWords();
                if (text.Trim() != "")
                {
                    urls.Add(TelegramLink.ForTitle(text).ToString());
                }
            }
            else if (LooksLikeChatReference(text))
            {
                FlushWords();
                if (TryParseChat(text, out var link))
                {
                    urls.Add(link.ToString());
                }
                else
                {
                    Logger.Warning("Not a Telegram chat link or username, skipping: {Input}", text);
                }
            }
            else
            {
                words.Add(text);
            }
        }

        FlushWords();
        return urls;

        void FlushWords()
        {
            if (words.Count == 0)
            {
                return;
            }

            urls.Add(TelegramLink.ForTitle(string.Join(" ", words)).ToString());
            words.Clear();
        }
    }

    private static bool LooksLikeChatReference(string text) =>
        text.StartsWith('@') || text.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
        text.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || BotApiChannelIdRegex().IsMatch(text);

    /// <summary>A t.me link, <c>@username</c>, or a bot API channel id (<c>-100</c> + the channel id).</summary>
    private static bool TryParseChat(string text, out TelegramLink link)
    {
        link = null!;
        if (text.StartsWith('@'))
        {
            return TelegramLink.TryParse($"https://t.me/{text[1..]}", out link!) &&
                   link.Kind == TelegramChatKind.Username && link.MessageId is null;
        }

        if (BotApiChannelIdRegex().Match(text) is { Success: true } match &&
            long.TryParse(match.Groups[1].Value, out var channelId) && channelId > 0)
        {
            link = new TelegramLink(TelegramChatKind.Channel, channelId.ToString());
            return true;
        }

        return TelegramLink.TryParse(text, out link!);
    }

    /// <summary>Splits on whitespace, keeping "quoted text" (quotes removed) as one token.</summary>
    private static List<(string Text, bool Quoted)> Tokenize(string input)
    {
        var tokens = new List<(string, bool)>();
        var current = new StringBuilder();
        var inQuotes = false;
        foreach (var c in input)
        {
            if (c == '"')
            {
                if (inQuotes || current.Length > 0)
                {
                    tokens.Add((current.ToString(), inQuotes));
                    current.Clear();
                }

                inQuotes = !inQuotes;
            }
            else if (char.IsWhiteSpace(c) && !inQuotes)
            {
                if (current.Length > 0)
                {
                    tokens.Add((current.ToString(), false));
                    current.Clear();
                }
            }
            else
            {
                current.Append(c);
            }
        }

        if (current.Length > 0)
        {
            // An unclosed quote takes the rest of the line
            tokens.Add((current.ToString(), inQuotes));
        }

        return tokens;
    }

    [GeneratedRegex(@"^-100(\d+)$")]
    private static partial Regex BotApiChannelIdRegex();
}
