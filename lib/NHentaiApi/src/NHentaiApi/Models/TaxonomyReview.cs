using System.Text.Json.Serialization;

namespace NHentaiApi.Models;

public class TaxonomyReview
{
    [JsonPropertyName("reviewer")] public UserSummary? Reviewer { get; set; }

    /// <summary>
    /// approve, reject, or escalate
    /// </summary>
    [JsonPropertyName("verdict")] public string? Verdict { get; set; }

    [JsonPropertyName("note")] public string? Note { get; set; }

    [JsonPropertyName("counted")] public bool Counted { get; set; }

    [JsonPropertyName("created_at")] public DateTimeOffset CreatedAt { get; set; }

    [JsonPropertyName("updated_at")] public DateTimeOffset UpdatedAt { get; set; }
}
