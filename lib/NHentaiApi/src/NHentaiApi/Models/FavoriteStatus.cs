using System.Text.Json.Serialization;

namespace NHentaiApi.Models;

public class FavoriteStatus
{
    [JsonPropertyName("favorited")] public bool Favorited { get; set; }

    [JsonPropertyName("num_favorites")] public int? NumFavorites { get; set; }
}
