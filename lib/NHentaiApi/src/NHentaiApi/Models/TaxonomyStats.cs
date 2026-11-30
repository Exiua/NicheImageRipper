using System.Text.Json.Serialization;

namespace NHentaiApi.Models;

public class TaxonomyStats
{
    [JsonPropertyName("pending")] public int Pending { get; set; }

    [JsonPropertyName("accepted_total")] public int AcceptedTotal { get; set; }

    [JsonPropertyName("rejected_total")] public int RejectedTotal { get; set; }

    [JsonPropertyName("withdrawn_total")] public int WithdrawnTotal { get; set; }

    [JsonPropertyName("accepted_30d")] public int Accepted30Days { get; set; }

    [JsonPropertyName("accepted_7d")] public int Accepted7Days { get; set; }

    [JsonPropertyName("created_30d")] public int Created30Days { get; set; }

    [JsonPropertyName("renamed_30d")] public int Renamed30Days { get; set; }

    [JsonPropertyName("merged_30d")] public int Merged30Days { get; set; }

    [JsonPropertyName("described_30d")] public int Described30Days { get; set; }

    [JsonPropertyName("trending_count")] public int TrendingCount { get; set; }

    [JsonPropertyName("active_count")] public int ActiveCount { get; set; }

    [JsonPropertyName("declined_count")] public int DeclinedCount { get; set; }

    [JsonPropertyName("held_count")] public int HeldCount { get; set; }

    [JsonPropertyName("recent_accepted")] public List<TaxonomySuggestion> RecentAccepted { get; set; } = [];
}
