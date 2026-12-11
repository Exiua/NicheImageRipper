namespace NicheImageRipper.SiteModules.Modules.PmvHaven.Models;

public sealed class PmvHavenAgeEstimationProgress
{
    public string Stage { get; init; } = "";
    public DateTimeOffset? UpdatedAt { get; init; }
    public double Pct { get; init; }
}
