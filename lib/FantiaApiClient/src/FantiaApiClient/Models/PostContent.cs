using System.Text.Json.Serialization;

namespace FantiaApiClient.Models;

public static class PostContentCategory
{
    public const string PhotoGallery = "photo_gallery";
    public const string File = "file";
    public const string Embed = "embed";
    public const string Blog = "blog";
    public const string Text = "text";
    public const string Product = "product";
}

public sealed class PostContentPhoto
{
    [JsonPropertyName("id")]
    public long Id { get; set; }

    [JsonPropertyName("url")]
    public ImageUrls? Url { get; set; }

    [JsonPropertyName("comment")]
    public string? Comment { get; set; }

    [JsonPropertyName("show_original_uri")]
    public string? ShowOriginalUri { get; set; }

    [JsonPropertyName("is_converted")]
    public bool? IsConverted { get; set; }
}

public sealed class PostContent
{
    [JsonPropertyName("id")]
    public long Id { get; set; }

    [JsonPropertyName("title")]
    public string? Title { get; set; }

    /// <summary>One of <see cref="PostContentCategory"/>.</summary>
    [JsonPropertyName("category")]
    public string? Category { get; set; }

    /// <summary>"visible" when the logged-in user can see this content, otherwise e.g. "invisible".</summary>
    [JsonPropertyName("visible_status")]
    public string? VisibleStatus { get; set; }

    [JsonPropertyName("published_state")]
    public string? PublishedState { get; set; }

    /// <summary>
    /// Text body. For <see cref="PostContentCategory.Blog"/> content this is a JSON string holding a Quill delta;
    /// use <see cref="BlogDelta.Parse"/> to read it.
    /// </summary>
    [JsonPropertyName("comment")]
    public string? Comment { get; set; }

    [JsonPropertyName("embed_url")]
    public string? EmbedUrl { get; set; }

    [JsonPropertyName("content_type")]
    public string? ContentType { get; set; }

    [JsonPropertyName("plan")]
    public Plan? Plan { get; set; }

    [JsonPropertyName("post_content_photos")]
    public List<PostContentPhoto>? PostContentPhotos { get; set; }

    [JsonPropertyName("post_id")]
    public long? PostId { get; set; }

    [JsonPropertyName("file_size")]
    public long? FileSize { get; set; }

    [JsonPropertyName("filename")]
    public string? Filename { get; set; }

    /// <summary>Site-relative download path for <see cref="PostContentCategory.File"/> content.</summary>
    [JsonPropertyName("download_uri")]
    public string? DownloadUri { get; set; }

    [JsonPropertyName("hls_uri")]
    public string? HlsUri { get; set; }

    [JsonPropertyName("is_converted")]
    public bool? IsConverted { get; set; }

    [JsonIgnore]
    public bool IsVisible => VisibleStatus == "visible";
}
