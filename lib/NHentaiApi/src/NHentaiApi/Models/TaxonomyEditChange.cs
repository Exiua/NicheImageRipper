using System.Text.Json.Serialization;

namespace NHentaiApi.Models;

public class TaxonomyEditChange
{
    [JsonPropertyName("field")] public string? Field { get; set; }

    [JsonPropertyName("old_value")] public string? OldValue { get; set; }

    [JsonPropertyName("new_value")] public string? NewValue { get; set; }
}
