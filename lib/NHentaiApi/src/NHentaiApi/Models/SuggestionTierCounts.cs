using System.Text.Json.Serialization;

namespace NHentaiApi.Models;

public class SuggestionTierCounts
{
    [JsonPropertyName("trending")] public int Trending { get; set; }

    [JsonPropertyName("active")] public int Active { get; set; }

    [JsonPropertyName("declined")] public int Declined { get; set; }

    [JsonPropertyName("hidden")] public int Hidden { get; set; }
}
