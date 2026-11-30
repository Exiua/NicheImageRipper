using System.Text.Json.Serialization;

namespace NHentaiApi.Models;

public class Comment
{
    [JsonPropertyName("id")] public int Id { get; set; }

    [JsonPropertyName("gallery_id")] public int GalleryId { get; set; }

    [JsonPropertyName("poster")] public PublicUser? Poster { get; set; }

    [JsonPropertyName("post_date")] public long PostDate { get; set; }

    [JsonPropertyName("body")] public string? Body { get; set; }
}
