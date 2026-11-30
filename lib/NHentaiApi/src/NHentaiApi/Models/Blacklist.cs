using System.Text.Json.Serialization;

namespace NHentaiApi.Models;

public class Blacklist
{
    [JsonPropertyName("tags")] public List<GalleryTag> Tags { get; set; } = [];

    [JsonPropertyName("count")] public int Count { get; set; }
}
