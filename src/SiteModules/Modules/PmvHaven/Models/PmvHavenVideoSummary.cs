using System.Text.Json;
using System.Text.Json.Serialization;

namespace NicheImageRipper.SiteModules.Modules.PmvHaven.Models;

/// <summary>
///     Fields shared by every video representation returned by the API
/// </summary>
public abstract class PmvHavenVideoSummary
{
    [JsonPropertyName("_id")]
    public string Id { get; init; } = "";

    public string Title { get; init; } = "";
    public string Uploader { get; init; } = "";
    public string UploaderUsername { get; init; } = "";
    public string? UploaderId { get; init; }
    public string VideoUrl { get; init; } = "";
    public string? ThumbnailUrl { get; init; }
    public PmvHavenThumbnailSizes? ThumbnailSizes { get; init; }
    public string? PreviewUrl { get; init; }
    public long Views { get; init; }
    public string Duration { get; init; } = "";
    public int Width { get; init; }
    public int Height { get; init; }
    public int Likes { get; init; }
    public int Dislikes { get; init; }
    public double BayesianRating { get; init; }
    public bool SeizureWarning { get; init; }
    public bool HasExtremeContent { get; init; }
    public bool HlsEnabled { get; init; }
    public DateTimeOffset? UploadDate { get; init; }
    public List<string> Top5Tags { get; init; } = [];
    public List<string> Tags { get; init; } = [];
    public List<string> StarsTags { get; init; } = [];
    public List<JsonElement> Music { get; init; } = [];
}
