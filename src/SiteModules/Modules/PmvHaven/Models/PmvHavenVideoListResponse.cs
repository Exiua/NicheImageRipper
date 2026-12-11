namespace NicheImageRipper.SiteModules.Modules.PmvHaven.Models;

public sealed class PmvHavenVideoListResponse : PmvHavenResponse
{
    public List<PmvHavenVideo> Videos { get; init; } = [];

    /// <summary>
    ///     Mirrors <see cref="Videos"/>
    /// </summary>
    public List<PmvHavenVideo> Data { get; init; } = [];

    public PmvHavenPagination? Pagination { get; init; }
    public int FilteredCount { get; init; }
}
