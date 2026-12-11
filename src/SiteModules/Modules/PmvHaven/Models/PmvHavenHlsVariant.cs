namespace NicheImageRipper.SiteModules.Modules.PmvHaven.Models;

public sealed class PmvHavenHlsVariant
{
    public string Resolution { get; init; } = "";
    public int Width { get; init; }
    public int Height { get; init; }
    public long Bandwidth { get; init; }
    public string PlaylistUrl { get; init; } = "";
    public string PlaylistKey { get; init; } = "";
    public List<string> SegmentKeys { get; init; } = [];
    public int SegmentCount { get; init; }
    public long AvgSegmentSize { get; init; }
    public long TotalSize { get; init; }
    public bool Cacheable { get; init; }
}
