using System.Text.Json.Serialization;

namespace NHentaiApi.Models;

public class GalleryTag
{
    [JsonPropertyName("id")] public int Id { get; set; }

    [JsonPropertyName("type")] public string? Type { get; set; }

    [JsonPropertyName("name")] public string? Name { get; set; }

    [JsonPropertyName("slug")] public string? Slug { get; set; }

    [JsonPropertyName("url")] public string? Url { get; set; }

    [JsonPropertyName("count")] public int Count { get; set; }

    [JsonPropertyName("description")] public string? Description { get; set; }

    [JsonPropertyName("is_community")] public bool? IsCommunity { get; set; }

    [JsonPropertyName("pending_describe_id")] public string? PendingDescribeId { get; set; }

    [JsonPropertyName("links")] public List<TagLink>? Links { get; set; }
}
