using System.Text.Json.Serialization;

namespace NHentaiApi.Models;

public class UserProfile : PublicUser
{
    [JsonPropertyName("date_joined")] public long DateJoined { get; set; }

    [JsonPropertyName("about")] public string? About { get; set; }

    [JsonPropertyName("favorite_tags")] public string? FavoriteTags { get; set; }

    [JsonPropertyName("recent_favorites")] public List<RecentFavorite> RecentFavorites { get; set; } = [];

    [JsonPropertyName("recent_comments")] public List<RecentComment> RecentComments { get; set; } = [];
}
