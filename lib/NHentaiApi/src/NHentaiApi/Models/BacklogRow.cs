using System.Text.Json.Serialization;

namespace NHentaiApi.Models;

/// <summary>
/// A pending tag-change suggestion plus the gallery it applies to.
/// </summary>
public class BacklogRow
{
    [JsonPropertyName("suggestion")] public GallerySuggestion? Suggestion { get; set; }

    [JsonPropertyName("gallery")] public BacklogGallery? Gallery { get; set; }
}
