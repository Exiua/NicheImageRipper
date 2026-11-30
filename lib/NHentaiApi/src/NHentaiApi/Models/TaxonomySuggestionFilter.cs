namespace NHentaiApi.Models;

/// <summary>
/// Filters shared by the pending and resolved taxonomy suggestion listings. Null values use the API's defaults.
/// </summary>
public class TaxonomySuggestionFilter
{
    /// <summary>
    /// Free-text search.
    /// </summary>
    public string? Query { get; set; }

    /// <summary>
    /// Comma-separated subset of create, rename, merge, describe, link.
    /// </summary>
    public string? Action { get; set; }

    /// <summary>
    /// with = has at least one comment, without = has none.
    /// </summary>
    public string? Discussion { get; set; }

    /// <summary>
    /// yes = edited, no = never edited.
    /// </summary>
    public string? Edited { get; set; }

    /// <summary>
    /// unreviewed, reviewed, approved, or rejected.
    /// </summary>
    public string? Review { get; set; }

    /// <summary>
    /// The proposed type on a create, otherwise the target tag's type.
    /// </summary>
    public string? TagType { get; set; }

    /// <summary>
    /// with = has at least one example gallery, without = has none.
    /// </summary>
    public string? Examples { get; set; }

    /// <summary>
    /// score, votes, comment_count, last_comment_at, or created_at. Resolved listings also accept resolved_at.
    /// </summary>
    public string? SortBy { get; set; }

    public SortDirection? Sort { get; set; }

    public int? Page { get; set; }

    public int? PerPage { get; set; }
}
