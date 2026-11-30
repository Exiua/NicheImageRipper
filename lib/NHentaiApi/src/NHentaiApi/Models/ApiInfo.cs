using System.Text.Json.Serialization;

namespace NHentaiApi.Models;

public class ApiInfo
{
    [JsonPropertyName("version")] public string? Version { get; set; }

    [JsonPropertyName("message")] public string? Message { get; set; }
}
