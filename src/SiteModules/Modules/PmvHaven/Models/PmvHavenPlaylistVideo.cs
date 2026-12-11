namespace NicheImageRipper.SiteModules.Modules.PmvHaven.Models;

/// <summary>
///     Video entry in a playlist's <c>videoDetails</c>
/// </summary>
public sealed class PmvHavenPlaylistVideo : PmvHavenVideoSummary
{
    public string? Description { get; init; }
    public long? FileSize { get; init; }
    public string? ContentType { get; init; }
    public string? HlsMasterPlaylistUrl { get; init; }
    public string? UploaderAvatar { get; init; }
    public string? OldId { get; init; }
    public List<PmvHavenTimelineThumbnail> TimelineThumbnails { get; init; } = [];
}
