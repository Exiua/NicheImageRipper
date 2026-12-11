namespace NicheImageRipper.SiteModules.Modules.PmvHaven.Models;

public sealed class PmvHavenThumbnailSizes
{
    public PmvHavenThumbnail? Xs { get; init; }
    public PmvHavenThumbnail? Sm { get; init; }
    public PmvHavenThumbnail? Md { get; init; }
    public PmvHavenThumbnail? Lg { get; init; }

    /// <summary>
    ///     The largest available thumbnail, or null if none are present
    /// </summary>
    public PmvHavenThumbnail? Largest => Lg ?? Md ?? Sm ?? Xs;
}
