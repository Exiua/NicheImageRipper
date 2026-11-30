using System.Text.Json.Serialization;

namespace NHentaiApi.Models.Requests;

internal class BlacklistUpdateRequest
{
    [JsonPropertyName("added")] public List<int> Added { get; set; } = [];

    [JsonPropertyName("removed")] public List<int> Removed { get; set; } = [];
}
