using System.Text.Json.Serialization;

namespace NicheImageRipper.SiteModules.Modules.PmvHaven.Models;

public sealed class PmvHavenTimelineThumbnail
{
    [JsonPropertyName("_id")]
    public string? Id { get; init; }

    public string Key { get; init; } = "";
    public string Url { get; init; } = "";
    public double CaptureTime { get; init; }
}
