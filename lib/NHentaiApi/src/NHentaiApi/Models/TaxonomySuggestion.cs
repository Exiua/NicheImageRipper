using System.Text.Json.Serialization;

namespace NHentaiApi.Models;

/// <summary>
/// A proposal to create, rename, merge, describe, or link a tag.
/// </summary>
public class TaxonomySuggestion
{
    [JsonPropertyName("id")] public Guid Id { get; set; }

    /// <summary>
    /// create, rename, merge, describe, or link
    /// </summary>
    [JsonPropertyName("action")] public string? Action { get; set; }

    /// <summary>
    /// pending, accepted, rejected, or withdrawn
    /// </summary>
    [JsonPropertyName("status")] public string? Status { get; set; }

    [JsonPropertyName("score")] public int Score { get; set; }

    [JsonPropertyName("voter_count")] public int VoterCount { get; set; }

    [JsonPropertyName("proposer")] public UserSummary? Proposer { get; set; }

    [JsonPropertyName("proposer_note")] public string? ProposerNote { get; set; }

    [JsonPropertyName("created_at")] public DateTimeOffset CreatedAt { get; set; }

    [JsonPropertyName("edited_at")] public DateTimeOffset? EditedAt { get; set; }

    [JsonPropertyName("resolved_at")] public DateTimeOffset? ResolvedAt { get; set; }

    [JsonPropertyName("resolution_note")] public string? ResolutionNote { get; set; }

    /// <summary>
    /// staff, review, or proposer
    /// </summary>
    [JsonPropertyName("resolved_via")] public string? ResolvedVia { get; set; }

    [JsonPropertyName("resolver")] public UserSummary? Resolver { get; set; }

    [JsonPropertyName("target_tag")] public TaxonomyTag? TargetTag { get; set; }

    [JsonPropertyName("merge_into_tag")] public TaxonomyTag? MergeIntoTag { get; set; }

    [JsonPropertyName("new_name")] public string? NewName { get; set; }

    [JsonPropertyName("new_type")] public string? NewType { get; set; }

    [JsonPropertyName("new_description")] public string? NewDescription { get; set; }

    [JsonPropertyName("link")] public TagLink? Link { get; set; }

    /// <summary>
    /// add or remove
    /// </summary>
    [JsonPropertyName("link_op")] public string? LinkOp { get; set; }

    [JsonPropertyName("accepted_type")] public string? AcceptedType { get; set; }

    [JsonPropertyName("accepted_name")] public string? AcceptedName { get; set; }

    [JsonPropertyName("accepted_description")] public string? AcceptedDescription { get; set; }

    [JsonPropertyName("resolved_tag")] public TaxonomyTag? ResolvedTag { get; set; }

    [JsonPropertyName("my_vote")] public int? MyVote { get; set; }

    /// <summary>
    /// trending, active, declined, hidden, or mine
    /// </summary>
    [JsonPropertyName("tier")] public string? Tier { get; set; }

    [JsonPropertyName("tier_page")] public int? TierPage { get; set; }

    [JsonPropertyName("comment_count")] public int CommentCount { get; set; }

    [JsonPropertyName("recent_comments")] public List<TaxonomyComment> RecentComments { get; set; } = [];

    [JsonPropertyName("review")] public TaxonomyReviewSummary? Review { get; set; }

    [JsonPropertyName("reviews")] public List<TaxonomyReview> Reviews { get; set; } = [];

    [JsonPropertyName("comments_closed")] public bool? CommentsClosed { get; set; }

    [JsonPropertyName("example_count")] public int ExampleCount { get; set; }

    [JsonPropertyName("examples_enabled")] public bool? ExamplesEnabled { get; set; }
}
