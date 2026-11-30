using System.Text.Json.Serialization;

namespace NHentaiApi.Models;

public class GallerySuggestionRef
{
    [JsonPropertyName("id")] public Guid Id { get; set; }

    [JsonPropertyName("score")] public int Score { get; set; }

    [JsonPropertyName("voter_count")] public int VoterCount { get; set; }

    [JsonPropertyName("my_vote")] public int? MyVote { get; set; }
}
