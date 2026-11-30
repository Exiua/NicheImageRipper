using System.Text.Json.Serialization;

namespace NHentaiApi.Models;

public class AnnouncementLink
{
    [JsonPropertyName("text")] public string? Text { get; set; }

    [JsonPropertyName("url")] public string? Url { get; set; }
}
