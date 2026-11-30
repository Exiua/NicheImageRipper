using System.Text.Json.Serialization;

namespace NHentaiApi.Models;

public class UserSummary
{
    [JsonPropertyName("id")] public int Id { get; set; }

    [JsonPropertyName("username")] public string? Username { get; set; }

    [JsonPropertyName("slug")] public string? Slug { get; set; }

    [JsonPropertyName("avatar_url")] public string? AvatarUrl { get; set; }
}
