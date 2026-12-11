namespace NicheImageRipper.SiteModules.Modules.PmvHaven.Models;

public sealed class PmvHavenPlaylistResponse : PmvHavenResponse
{
    public PmvHavenPlaylist? Data { get; init; }
    public PmvHavenPagination? Pagination { get; init; }
}
