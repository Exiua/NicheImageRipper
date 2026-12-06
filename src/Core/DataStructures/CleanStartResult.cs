namespace NicheImageRipper.Core.DataStructures;

public enum CleanStartOutcome
{
    /// <summary>A rip is running, so nothing was changed.</summary>
    Busy,
    /// <summary>There's no URL to rip.</summary>
    QueueEmpty,
    /// <summary>Nothing was left behind by an earlier rip of the URL, so it's ripped normally.</summary>
    NoPreviousRip,
    /// <summary>The URL's saved data was cleared, and its download folder is deleted once the next rip parses it.</summary>
    Cleaned,
}

/// <param name="Url">The URL at the head of the queue, or null if there's none.</param>
public record CleanStartResult(CleanStartOutcome Outcome, string? Url);
