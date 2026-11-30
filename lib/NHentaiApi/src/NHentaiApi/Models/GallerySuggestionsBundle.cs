using System.Text.Json.Serialization;

namespace NHentaiApi.Models;

public class GallerySuggestionsBundle
{
    [JsonPropertyName("trending")] public List<GallerySuggestion> Trending { get; set; } = [];

    [JsonPropertyName("active")] public List<GallerySuggestion> Active { get; set; } = [];

    /// <summary>
    /// The authenticated user's own pending suggestions on the gallery.
    /// </summary>
    [JsonPropertyName("mine")] public List<GallerySuggestion> Mine { get; set; } = [];

    [JsonPropertyName("counts")] public SuggestionTierCounts? Counts { get; set; }
}
