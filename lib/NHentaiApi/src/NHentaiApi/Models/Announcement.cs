using System.Text.Json.Serialization;

namespace NHentaiApi.Models;

public class Announcement
{
    [JsonPropertyName("message")] public string? Message { get; set; }

    [JsonPropertyName("links")] public List<AnnouncementLink> Links { get; set; } = [];
}
