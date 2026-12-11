namespace NicheImageRipper.SiteModules.Modules.PmvHaven.Models;

/// <summary>
///     Pagination block. Video listings report HasNext/HasPrev/TotalVideos, playlists report HasMore.
/// </summary>
public sealed class PmvHavenPagination
{
    public int Page { get; init; }
    public int Limit { get; init; }
    public int Total { get; init; }
    public int? TotalVideos { get; init; }
    public int TotalPages { get; init; }
    public bool? HasNext { get; init; }
    public bool? HasPrev { get; init; }
    public bool? HasMore { get; init; }

    public bool HasNextPage => HasNext ?? HasMore ?? Page < TotalPages;
}
