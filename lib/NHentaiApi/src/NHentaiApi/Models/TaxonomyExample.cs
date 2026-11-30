using System.Text.Json.Serialization;

namespace NHentaiApi.Models;

/// <summary>
/// A gallery attached to a suggestion as an example, with the pages cited.
/// </summary>
public class TaxonomyExample
{
    [JsonPropertyName("gallery")] public GalleryListItem? Gallery { get; set; }

    [JsonPropertyName("pages")] public List<GalleryPage> Pages { get; set; } = [];

    [JsonPropertyName("note")] public string? Note { get; set; }

    [JsonPropertyName("added_by")] public UserSummary? AddedBy { get; set; }

    [JsonPropertyName("created_at")] public DateTimeOffset CreatedAt { get; set; }
}
