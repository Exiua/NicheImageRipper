using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using NicheImageRipper.Sdk.Exceptions;
using Serilog;

namespace NicheImageRipper.SiteModules.Modules.Youtube;

/// <summary>An image of a channel post. <see cref="Index"/> is its position within the post.</summary>
public sealed record YoutubePostImage(string PostId, int Index, string Url);

/// <summary>The channel the posts belong to and their images, newest post first.</summary>
public sealed record YoutubeChannelPosts(string? ChannelName, string? Handle, List<YoutubePostImage> Images);

/// <summary>
///     Reads the images of a channel's posts tab, which yt-dlp doesn't support. The first posts come from the
///     <c>ytInitialData</c> JSON embedded in the page, the rest from the <c>youtubei/v1/browse</c> endpoint the page
///     itself pages with.
/// </summary>
public sealed partial class YoutubePostsScraper(HttpClient httpClient, string userAgent)
{
    private const string BrowseEndpoint = "https://www.youtube.com/youtubei/v1/browse?prettyPrint=false";

    // Skips the EU cookie consent page, which would otherwise replace the channel page
    private const string ConsentCookie = "SOCS=CAI";

    private static readonly ILogger Logger = Log.ForContext<YoutubePostsScraper>();

    /// <summary>
    ///     Gets the images of every post on the posts tab at <paramref name="postsUrl"/>. Paging stops after the first
    ///     page holding a post <paramref name="isKnownPost"/> returns true for, as the feed is newest first.
    /// </summary>
    public async Task<YoutubeChannelPosts> GetPostsAsync(string postsUrl, Func<string, bool> isKnownPost,
                                                         CancellationToken cancellationToken = default)
    {
        using var request = CreateRequest(HttpMethod.Get, postsUrl);
        using var response = await httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        var html = await response.Content.ReadAsStringAsync(cancellationToken);

        var dataMatch = InitialDataRegex().Match(html);
        if (!dataMatch.Success)
        {
            throw new RipperException("Could not find the posts data on the YouTube page");
        }

        var data = JsonNode.Parse(dataMatch.Groups[1].Value);
        var clientVersion = ClientVersionRegex().Match(html).Groups[1].Value;

        var metadata = data?["metadata"]?["channelMetadataRenderer"];
        var channelName = metadata?["title"]?.GetValue<string>();
        var handle = metadata?["vanityChannelUrl"]?.GetValue<string>().Split('/')[^1];

        var images = new List<YoutubePostImage>();
        var seenTokens = new HashSet<string>();
        var page = data;
        while (true)
        {
            var posts = new List<JsonObject>();
            string? token = null;
            FindFeed(page, posts, ref token);

            var reachedKnown = false;
            foreach (var post in posts)
            {
                var postId = post["postId"]?.GetValue<string>();
                if (postId is null)
                {
                    continue;
                }

                reachedKnown |= isKnownPost(postId);
                images.AddRange(GetImageUrls(post).Select((url, i) => new YoutubePostImage(postId, i, url)));
            }

            Logger.Debug("Found {Count} posts on a page of {Url}", posts.Count, postsUrl);
            if (reachedKnown || token is null || !seenTokens.Add(token))
            {
                break;
            }

            page = await GetContinuationAsync(token, clientVersion, cancellationToken);
        }

        return new YoutubeChannelPosts(channelName, handle, images);
    }

    /// <summary>The file extension of an image, read from the Content-Type of a HEAD request.</summary>
    public async Task<string> GetExtensionAsync(string url, CancellationToken cancellationToken = default)
    {
        using var request = CreateRequest(HttpMethod.Head, url);
        using var response = await httpClient.SendAsync(request, cancellationToken);
        return response.Content.Headers.ContentType?.MediaType switch
        {
            "image/png" => ".png",
            "image/webp" => ".webp",
            "image/gif" => ".gif",
            _ => ".jpg",
        };
    }

    private async Task<JsonNode?> GetContinuationAsync(string token, string clientVersion,
                                                       CancellationToken cancellationToken)
    {
        using var request = CreateRequest(HttpMethod.Post, BrowseEndpoint);
        request.Content = JsonContent.Create(new
        {
            context = new { client = new { clientName = "WEB", clientVersion, hl = "en" } },
            continuation = token,
        });
        using var response = await httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        return JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
    }

    private HttpRequestMessage CreateRequest(HttpMethod method, string url)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.TryAddWithoutValidation("User-Agent", userAgent);
        request.Headers.TryAddWithoutValidation("Accept-Language", "en-US,en;q=0.9");
        request.Headers.TryAddWithoutValidation("Cookie", ConsentCookie);
        return request;
    }

    /// <summary>
    ///     Finds the feed: the list holding the post threads, which ends with the token for the next page. The page
    ///     holds other continuation items (other tabs and sections), so only the one next to the posts is used.
    ///     Reposts of other channels' posts (<c>sharedPostRenderer</c>) are left out.
    /// </summary>
    private static void FindFeed(JsonNode? node, List<JsonObject> posts, ref string? token)
    {
        switch (node)
        {
            case JsonArray array when array.Any(item => item is JsonObject o && o.ContainsKey("backstagePostThreadRenderer")):
                foreach (var item in array.OfType<JsonObject>())
                {
                    if (item["backstagePostThreadRenderer"]?["post"]?["backstagePostRenderer"] is JsonObject post)
                    {
                        posts.Add(post);
                    }
                    else if (item["continuationItemRenderer"]?["continuationEndpoint"]?["continuationCommand"]?["token"]
                             is JsonValue value)
                    {
                        token = value.GetValue<string>();
                    }
                }

                break;
            case JsonArray array:
                foreach (var item in array)
                {
                    FindFeed(item, posts, ref token);
                }

                break;
            case JsonObject obj:
                foreach (var (_, value) in obj)
                {
                    FindFeed(value, posts, ref token);
                }

                break;
        }
    }

    /// <summary>A post's images at full size. Posts with a video, a poll or only text have none.</summary>
    private static IEnumerable<string> GetImageUrls(JsonObject post)
    {
        var attachment = post["backstageAttachment"];
        var renderers = attachment?["postMultiImageRenderer"]?["images"] is JsonArray multi
            ? multi.Select(image => image?["backstageImageRenderer"])
            : [attachment?["backstageImageRenderer"]];

        foreach (var renderer in renderers)
        {
            if (renderer?["image"]?["thumbnails"] is JsonArray { Count: > 0 } thumbnails
                && thumbnails[^1]?["url"]?.GetValue<string>() is { } url)
            {
                yield return ToOriginalSize(url);
            }
        }
    }

    /// <summary>
    ///     The URLs end in sizing options (e.g. <c>=s2842-c-fcrop64=...-rw-nd-v1</c>) that scale, crop and convert
    ///     the image to WebP. <c>=s0</c> gets the uploaded file instead.
    /// </summary>
    private static string ToOriginalSize(string url)
    {
        if (url.StartsWith("//"))
        {
            url = "https:" + url;
        }

        var optionsStart = url.IndexOf('=');
        return (optionsStart < 0 ? url : url[..optionsStart]) + "=s0";
    }

    [GeneratedRegex(@"var ytInitialData = (\{.*?\});</script>", RegexOptions.Singleline)]
    private static partial Regex InitialDataRegex();

    [GeneratedRegex("\"INNERTUBE_CLIENT_VERSION\":\"([^\"]+)\"")]
    private static partial Regex ClientVersionRegex();
}
