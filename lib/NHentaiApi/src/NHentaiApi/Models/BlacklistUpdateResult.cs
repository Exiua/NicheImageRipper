using System.Text.Json.Serialization;

namespace NHentaiApi.Models;

public class BlacklistUpdateResult
{
    [JsonPropertyName("success")] public bool Success { get; set; }

    [JsonPropertyName("count")] public int Count { get; set; }
}
