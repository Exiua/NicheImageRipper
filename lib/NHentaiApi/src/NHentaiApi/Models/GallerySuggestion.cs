using System.Text.Json.Serialization;

namespace NHentaiApi.Models;

/// <summary>
/// A proposal to add a tag to, or remove a tag from, a gallery.
/// </summary>
public class GallerySuggestion
{
    [JsonPropertyName("id")] public Guid Id { get; set; }

    [JsonPropertyName("gallery_id")] public int GalleryId { get; set; }

    [JsonPropertyName("tag")] public GalleryTag? Tag { get; set; }

    /// <summary>
    /// add or remove
    /// </summary>
    [JsonPropertyName("action")] public string? Action { get; set; }

    /// <summary>
    /// pending, accepted, rejected, or superseded
    /// </summary>
    [JsonPropertyName("status")] public string? Status { get; set; }

    [JsonPropertyName("score")] public int? Score { get; set; }

    [JsonPropertyName("voter_count")] public int VoterCount { get; set; }

    [JsonPropertyName("proposer")] public UserSummary? Proposer { get; set; }

    [JsonPropertyName("created_at")] public DateTimeOffset CreatedAt { get; set; }

    [JsonPropertyName("resolved_at")] public DateTimeOffset? ResolvedAt { get; set; }

    [JsonPropertyName("resolver")] public UserSummary? Resolver { get; set; }

    [JsonPropertyName("resolution_note")] public string? ResolutionNote { get; set; }

    [JsonPropertyName("reverted_at")] public DateTimeOffset? RevertedAt { get; set; }

    [JsonPropertyName("reverter")] public UserSummary? Reverter { get; set; }

    [JsonPropertyName("my_vote")] public int? MyVote { get; set; }

    /// <summary>
    /// trending, active, declined, or hidden
    /// </summary>
    [JsonPropertyName("tier")] public string? Tier { get; set; }
}
