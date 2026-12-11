namespace NicheImageRipper.SiteModules.Modules.PmvHaven.Models;

public sealed class PmvHavenRelativeRating
{
    public double Percentile { get; init; }
    public PmvHavenRatingTier? Tier { get; init; }
}
