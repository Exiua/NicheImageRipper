using System.Text.Json;

namespace NicheImageRipper.SiteModules.Modules.PmvHaven.Models;

public sealed class PmvHavenAgeEstimation
{
    public string Status { get; init; } = "";
    public List<JsonElement> Under18Timestamps { get; init; } = [];
    public List<JsonElement> Histogram { get; init; } = [];
    public List<JsonElement> Detections { get; init; } = [];
    public DateTimeOffset? RequestedAt { get; init; }
    public PmvHavenUserReference? RequestedBy { get; init; }
    public DateTimeOffset? StartedAt { get; init; }
    public PmvHavenAgeEstimationProgress? Progress { get; init; }
    public DateTimeOffset? CompletedAt { get; init; }
    public string? Error { get; init; }
}
