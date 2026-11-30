using System.Text.Json.Serialization;

namespace NHentaiApi.Models;

/// <summary>
/// A link inside a comment body, resolved to the gallery or suggestion it points to.
/// </summary>
public class LinkPreview
{
    /// <summary>
    /// gallery or taxonomy, deciding which of <see cref="Gallery"/> and <see cref="Suggestion"/> is set.
    /// </summary>
    [JsonPropertyName("kind")] public string? Kind { get; set; }

    [JsonPropertyName("start")] public int Start { get; set; }

    [JsonPropertyName("end")] public int End { get; set; }

    [JsonPropertyName("matched")] public string? Matched { get; set; }

    [JsonPropertyName("gallery")] public GalleryListItem? Gallery { get; set; }

    [JsonPropertyName("suggestion")] public TaxonomySuggestion? Suggestion { get; set; }
}
