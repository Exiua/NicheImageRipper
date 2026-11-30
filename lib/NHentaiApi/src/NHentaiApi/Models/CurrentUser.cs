using System.Text.Json.Serialization;

namespace NHentaiApi.Models;

public class CurrentUser : PublicUser
{
    [JsonPropertyName("theme")] public string? Theme { get; set; }

    [JsonPropertyName("permissions")] public List<string> Permissions { get; set; } = [];

    [JsonPropertyName("about")] public string? About { get; set; }

    [JsonPropertyName("favorite_tags")] public string? FavoriteTags { get; set; }

    /// <summary>
    /// Always null when authenticated with an API key.
    /// </summary>
    [JsonPropertyName("email")] public string? Email { get; set; }
}
