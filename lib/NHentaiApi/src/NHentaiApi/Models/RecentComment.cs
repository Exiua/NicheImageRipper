using System.Text.Json.Serialization;

namespace NHentaiApi.Models;

public class RecentComment
{
    [JsonPropertyName("id")] public int Id { get; set; }

    [JsonPropertyName("gallery_id")] public int GalleryId { get; set; }

    [JsonPropertyName("body")] public string? Body { get; set; }

    [JsonPropertyName("post_date")] public long PostDate { get; set; }

    [JsonPropertyName("gallery_title")] public string? GalleryTitle { get; set; }
}
