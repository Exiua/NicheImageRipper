using System.Text.Json.Serialization;

namespace FantiaApiClient.Models;

public sealed class Tag
{
    [JsonPropertyName("name")]
    public string? Name { get; set; }
}

public sealed class Post
{
    [JsonPropertyName("id")]
    public long Id { get; set; }

    [JsonPropertyName("title")]
    public string? Title { get; set; }

    [JsonPropertyName("comment")]
    public string? Comment { get; set; }

    /// <summary>"general" or "adult".</summary>
    [JsonPropertyName("rating")]
    public string? Rating { get; set; }

    [JsonPropertyName("thumb")]
    public ImageUrls? Thumb { get; set; }

    [JsonPropertyName("thumb_micro")]
    public string? ThumbMicro { get; set; }

    /// <summary>RFC 1123-style date string, e.g. "Sat, 07 Oct 2023 20:00:00 +0900".</summary>
    [JsonPropertyName("posted_at")]
    public string? PostedAt { get; set; }

    [JsonPropertyName("converted_at")]
    public string? ConvertedAt { get; set; }

    [JsonPropertyName("likes_count")]
    public int? LikesCount { get; set; }

    [JsonPropertyName("liked")]
    public bool? Liked { get; set; }

    [JsonPropertyName("is_blog")]
    public bool? IsBlog { get; set; }

    [JsonPropertyName("status")]
    public string? Status { get; set; }

    /// <summary>Body of blog-style posts. Quill delta JSON; use <see cref="BlogDelta.Parse"/>.</summary>
    [JsonPropertyName("blog_comment")]
    public string? BlogComment { get; set; }

    [JsonPropertyName("fanclub")]
    public Fanclub? Fanclub { get; set; }

    [JsonPropertyName("tags")]
    public List<Tag>? Tags { get; set; }

    [JsonPropertyName("post_contents")]
    public List<PostContent>? PostContents { get; set; }

    [JsonPropertyName("is_fanclub_joined")]
    public bool? IsFanclubJoined { get; set; }

    [JsonPropertyName("comment_count")]
    public int? CommentCount { get; set; }

    /// <summary>Neighbouring posts in the fanclub (summary fields only).</summary>
    [JsonPropertyName("links")]
    public PostLinks? Links { get; set; }

    [JsonIgnore]
    public DateTimeOffset? PostedAtDate => ParseDate(PostedAt);

    /// <summary>Parses Fantia's "Sun, 22 Nov 2026 22:30:00 +0900" format (and ISO 8601 as a fallback).</summary>
    internal static DateTimeOffset? ParseDate(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        return DateTimeOffset.TryParseExact(value, "ddd, dd MMM yyyy HH:mm:ss zzz",
                   System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None,
                   out var date)
               || DateTimeOffset.TryParse(value, System.Globalization.CultureInfo.InvariantCulture,
                   System.Globalization.DateTimeStyles.None, out date)
            ? date
            : null;
    }
}

public sealed class PostLinks
{
    [JsonPropertyName("previous")]
    public Post? Previous { get; set; }

    [JsonPropertyName("next")]
    public Post? Next { get; set; }
}

public sealed class PostResponse
{
    [JsonPropertyName("post")]
    public Post? Post { get; set; }
}
