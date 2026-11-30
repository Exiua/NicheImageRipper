using System.Text.Json.Serialization;

namespace NHentaiApi.Models;

/// <summary>
/// A social link on an artist or group tag.
/// </summary>
public class TagLink
{
    [JsonPropertyName("id")] public int? Id { get; set; }

    [JsonPropertyName("service")] public string? Service { get; set; }

    [JsonPropertyName("label")] public string? Label { get; set; }

    [JsonPropertyName("url")] public string? Url { get; set; }

    [JsonPropertyName("handle")] public string? Handle { get; set; }
}
