using System.Text.Json.Serialization;

namespace NHentaiApi.Models;

/// <summary>
/// Lightweight gallery used in list views.
/// </summary>
public class GalleryListItem
{
    [JsonPropertyName("id")] public int Id { get; set; }

    [JsonPropertyName("media_id")] public string? MediaId { get; set; }

    [JsonPropertyName("english_title")] public string? EnglishTitle { get; set; }

    [JsonPropertyName("japanese_title")] public string? JapaneseTitle { get; set; }

    [JsonPropertyName("thumbnail")] public string? Thumbnail { get; set; }

    [JsonPropertyName("thumbnail_width")] public int ThumbnailWidth { get; set; }

    [JsonPropertyName("thumbnail_height")] public int ThumbnailHeight { get; set; }

    [JsonPropertyName("num_pages")] public int NumPages { get; set; }

    [JsonPropertyName("num_favorites")] public int NumFavorites { get; set; }

    [JsonPropertyName("tag_ids")] public List<int> TagIds { get; set; } = [];

    [JsonPropertyName("blacklisted")] public bool Blacklisted { get; set; }

    /// <summary>
    /// The open suggestion the gallery is listed under. Only set for the pending sorts of tagged galleries.
    /// </summary>
    [JsonPropertyName("suggestion")] public GallerySuggestionRef? Suggestion { get; set; }
}
