using System.Text.Json.Serialization;

namespace NHentaiApi.Models;

public class CdnConfig
{
    [JsonPropertyName("image_servers")] public List<string> ImageServers { get; set; } = [];

    [JsonPropertyName("thumb_servers")] public List<string> ThumbServers { get; set; } = [];
}
