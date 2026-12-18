using System.Text.Json.Serialization;

namespace FantiaApiClient.Models;

public sealed class FanclubUser
{
    [JsonPropertyName("id")]
    public long Id { get; set; }

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("image")]
    public ImageUrls? Image { get; set; }

    [JsonPropertyName("profile_text")]
    public string? ProfileText { get; set; }

    [JsonPropertyName("has_fanclub")]
    public bool? HasFanclub { get; set; }
}
