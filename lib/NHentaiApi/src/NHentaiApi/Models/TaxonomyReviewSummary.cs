using System.Text.Json.Serialization;

namespace NHentaiApi.Models;

public class TaxonomyReviewSummary
{
    [JsonPropertyName("approvals")] public int Approvals { get; set; }

    [JsonPropertyName("rejections")] public int Rejections { get; set; }

    [JsonPropertyName("quorum")] public int Quorum { get; set; }

    /// <summary>
    /// Whether the suggestion is waiting on an admin.
    /// </summary>
    [JsonPropertyName("held")] public bool Held { get; set; }

    [JsonPropertyName("mine")] public string? Mine { get; set; }
}
