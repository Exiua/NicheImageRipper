using System.Text.Json.Serialization;

namespace FantiaApiClient.Models;

/// <summary>
/// The set of renditions Fantia returns for an image. Which keys are present depends on the image kind
/// (post thumbnail, gallery photo, fanclub icon/cover, user avatar).
/// </summary>
public sealed class ImageUrls
{
    [JsonPropertyName("micro")]
    public string? Micro { get; set; }

    [JsonPropertyName("small")]
    public string? Small { get; set; }

    [JsonPropertyName("thumb")]
    public string? Thumb { get; set; }

    [JsonPropertyName("medium")]
    public string? Medium { get; set; }

    [JsonPropertyName("large")]
    public string? Large { get; set; }

    [JsonPropertyName("main")]
    public string? Main { get; set; }

    [JsonPropertyName("ogp")]
    public string? Ogp { get; set; }

    [JsonPropertyName("original")]
    public string? Original { get; set; }

    /// <summary>The highest-quality URL available.</summary>
    [JsonIgnore]
    public string? Best => Original ?? Main ?? Large ?? Medium ?? Thumb ?? Small ?? Micro ?? Ogp;
}
