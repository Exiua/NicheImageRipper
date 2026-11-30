using System.Text.Json.Serialization;

namespace NHentaiApi.Models;

public class TaxonomyEdit
{
    [JsonPropertyName("id")] public Guid Id { get; set; }

    [JsonPropertyName("created_at")] public DateTimeOffset CreatedAt { get; set; }

    [JsonPropertyName("summary")] public string? Summary { get; set; }

    [JsonPropertyName("changes")] public List<TaxonomyEditChange> Changes { get; set; } = [];

    [JsonPropertyName("editor")] public UserSummary? Editor { get; set; }
}
