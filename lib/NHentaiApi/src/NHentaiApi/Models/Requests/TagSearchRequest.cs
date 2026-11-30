using System.Text.Json.Serialization;

namespace NHentaiApi.Models.Requests;

internal class TagSearchRequest
{
    [JsonPropertyName("type")] public string? Type { get; set; }

    [JsonPropertyName("query")] public string? Query { get; set; }

    [JsonPropertyName("limit")] public int Limit { get; set; }
}
