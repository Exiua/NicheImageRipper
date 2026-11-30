using System.Text.Json.Serialization;

namespace NHentaiApi.Models;

public class BacklogGallery
{
    [JsonPropertyName("id")] public int Id { get; set; }

    [JsonPropertyName("media_id")] public string? MediaId { get; set; }

    [JsonPropertyName("thumbnail")] public string? Thumbnail { get; set; }

    [JsonPropertyName("thumbnail_width")] public int ThumbnailWidth { get; set; }

    [JsonPropertyName("thumbnail_height")] public int ThumbnailHeight { get; set; }

    [JsonPropertyName("english_title")] public string? EnglishTitle { get; set; }

    [JsonPropertyName("japanese_title")] public string? JapaneseTitle { get; set; }

    [JsonPropertyName("num_pages")] public int NumPages { get; set; }

    [JsonPropertyName("num_favorites")] public int NumFavorites { get; set; }

    [JsonPropertyName("upload_date")] public long UploadDate { get; set; }

    [JsonPropertyName("age_days")] public int AgeDays { get; set; }

    [JsonPropertyName("tags")] public List<GalleryTag> Tags { get; set; } = [];
}
