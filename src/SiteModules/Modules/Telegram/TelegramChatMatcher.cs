using NicheImageRipper.Sdk.Exceptions;
using TL;

namespace NicheImageRipper.SiteModules.Modules.Telegram;

public static class TelegramChatMatcher
{
    private const int MaxListedCandidates = 10;

    /// <summary>
    ///     The chat whose title is <paramref name="title"/> (ignoring case), or else the only one whose title contains
    ///     it. Throws, listing the candidates with their links, when there's no match or more than one.
    /// </summary>
    public static ChatBase Match(string title, IEnumerable<ChatBase> chats)
    {
        title = title.Trim();
        var all = chats.Where(c => !string.IsNullOrEmpty(c.Title)).ToList();
        var exact = all.Where(c => string.Equals(c.Title.Trim(), title, StringComparison.OrdinalIgnoreCase)).ToList();
        if (exact.Count == 1)
        {
            return exact[0];
        }

        var candidates = exact.Count > 1
            ? exact
            : all.Where(c => c.Title.Contains(title, StringComparison.OrdinalIgnoreCase)).ToList();
        if (candidates.Count == 1)
        {
            return candidates[0];
        }

        if (candidates.Count == 0)
        {
            throw new RipperException($"No Telegram chat you're in is called \"{title}\"");
        }

        var listed = candidates.Take(MaxListedCandidates)
                               .Select(c => $"{c.Title} ({TelegramLink.ForChat(c)})");
        var more = candidates.Count > MaxListedCandidates
            ? $" and {candidates.Count - MaxListedCandidates} more"
            : "";
        throw new RipperException(
            $"\"{title}\" matches {candidates.Count} Telegram chats; queue one by its link instead: " +
            string.Join(", ", listed) + more);
    }
}
