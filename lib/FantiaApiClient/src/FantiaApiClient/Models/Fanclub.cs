using System.Text.Json.Serialization;

namespace FantiaApiClient.Models;

public sealed class Fanclub
{
    [JsonPropertyName("id")]
    public long Id { get; set; }

    [JsonPropertyName("user")]
    public FanclubUser? User { get; set; }

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("creator_name")]
    public string? CreatorName { get; set; }

    [JsonPropertyName("fanclub_name")]
    public string? FanclubName { get; set; }

    [JsonPropertyName("fanclub_name_with_creator_name")]
    public string? FanclubNameWithCreatorName { get; set; }

    [JsonPropertyName("fanclub_name_or_creator_name")]
    public string? FanclubNameOrCreatorName { get; set; }

    [JsonPropertyName("title")]
    public string? Title { get; set; }

    [JsonPropertyName("comment")]
    public string? Comment { get; set; }

    [JsonPropertyName("cover")]
    public ImageUrls? Cover { get; set; }

    [JsonPropertyName("icon")]
    public ImageUrls? Icon { get; set; }

    [JsonPropertyName("is_join")]
    public bool? IsJoin { get; set; }

    [JsonPropertyName("fan_count")]
    public int? FanCount { get; set; }

    [JsonPropertyName("posts_count")]
    public int? PostsCount { get; set; }

    [JsonPropertyName("products_count")]
    public int? ProductsCount { get; set; }

    [JsonPropertyName("category")]
    public FanclubCategory? Category { get; set; }

    [JsonPropertyName("plans")]
    public List<Plan>? Plans { get; set; }

    /// <summary>The newest few posts (summary fields only, no contents).</summary>
    [JsonPropertyName("recent_posts")]
    public List<Post>? RecentPosts { get; set; }

    /// <summary>
    /// The plan the logged-in user is subscribed to, if any. Prefer this over <see cref="IsJoin"/>, which has been
    /// seen as false for a paying member.
    /// </summary>
    [JsonIgnore]
    public Plan? JoinedPlan => Plans?.FirstOrDefault(p => p.IsJoined);
}

public sealed class FanclubCategory
{
    [JsonPropertyName("id")]
    public long Id { get; set; }

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("slug")]
    public string? Slug { get; set; }
}

public sealed class FanclubResponse
{
    [JsonPropertyName("fanclub")]
    public Fanclub? Fanclub { get; set; }
}

/// <summary>Response of <c>/api/v1/me/fanclubs</c>.</summary>
public sealed class JoinedFanclubsResponse
{
    [JsonPropertyName("result")]
    public bool Result { get; set; }

    [JsonPropertyName("fanclub_ids")]
    public List<long> FanclubIds { get; set; } = [];
}
