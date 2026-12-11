namespace NicheImageRipper.SiteModules.Modules.PmvHaven.Models;

/// <summary>
///     Video entry returned by video listing endpoints
/// </summary>
public class PmvHavenVideo : PmvHavenVideoSummary
{
    public int DurationSeconds { get; init; }
    public double AspectRatio { get; init; }
    public string FeaturedStar { get; init; } = "";
    public string OriginalCreator { get; init; } = "";
    public string Key { get; init; } = "";
    public double WeightedLikes { get; init; }
    public double WeightedDislikes { get; init; }
    public bool HasGayContent { get; init; }
    public bool HasTransContent { get; init; }
    public bool HasExplicitContent { get; init; }
    public bool HasVoiceOver { get; init; }
    public bool IsRemix { get; init; }
    public bool IsPromotional { get; init; }
    public string HlsStatus { get; init; } = "";
    public DateTimeOffset? ReleaseDate { get; init; }
    public bool IsReleased { get; init; }
    public string ModerationStatus { get; init; } = "";
    public string? UploaderAvatarUrl { get; init; }
    public List<string> UploaderRanks { get; init; } = [];
    public PmvHavenRelativeRating? RelativeRating { get; init; }
    public double WatchProgress { get; init; }
}
