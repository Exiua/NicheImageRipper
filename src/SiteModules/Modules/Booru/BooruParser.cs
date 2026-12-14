using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using NicheImageRipper.Sdk.Common.ExtensionMethods;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.Exceptions;
using NicheImageRipper.Sdk.SiteParsing;
using WebDriver = NicheImageRipper.Sdk.Driver.WebDriver;

namespace NicheImageRipper.SiteModules.Modules.Booru;

public abstract partial class BooruParser : HtmlParser, IUpdatableHtmlParser
{
    // Posts are only added, so by default paging stops at posts ripped before. A full diff lists every post to also
    // catch older posts that were given the searched tags since the last rip
    public static GalleryUpdateStrategy DefaultUpdateStrategy => GalleryUpdateStrategy.NewItemsOnly;

    public static GalleryUpdateStrategy[] SupportedUpdateStrategies =>
        [GalleryUpdateStrategy.NewItemsOnly, GalleryUpdateStrategy.FullDiff];

    // Searches list posts newest first (unless an order: tag says otherwise)
    public NewItemPlacement NewItemPlacement => NewItemPlacement.Start;
    public GalleryUpdateContext? UpdateContext { get; set; }

    /// <summary>
    ///     Item keys of the links parsed, by URL. Not cleared between boorus, as <see cref="AllBooruParser"/> parses
    ///     several into one rip; a URL always gets the same key.
    /// </summary>
    private readonly Dictionary<string, string> _itemKeys = [];

    /// <summary>
    ///     Posts are keyed by booru and post id (<c>{booru}:{id}</c>), so a post is the same item if its file moves,
    ///     and paging can stop at posts ripped before. Links without a post id are their URL.
    /// </summary>
    public string GetItemKey(FileLink link) => _itemKeys.GetValueOrDefault(link.Url, link.Url);

    public static string GetItemKey(Booru site, string postId) => $"{site.ToString().ToLowerInvariant()}:{postId}";

    protected BooruParser(WebDriver driver,  Dictionary<string, string> requestHeaders,
                          FilenameScheme filenameScheme = FilenameScheme.Original) : base(driver, 
        requestHeaders, filenameScheme)
    {
    }

    /// <summary>
    ///     Make requests to booru-like sites and extract image links
    /// </summary>
    /// <returns>A RipInfo object containing the image links and the directory name</returns>
    protected async Task<RipInfo> BooruParse(Booru site, string? tags = null,
                                             CancellationToken cancellationToken = default)
    {
        if (tags is null)
        {
            Logger.Debug("Parsing {SiteName}", site);
        }
        else
        {
            Logger.Debug("Parsing {SiteName} with tags: {Tags}", site, tags);
        }

        var metadata = site.GetMetadata();
        var siteName = metadata.SiteName;
        var baseUrl = metadata.GetFullBaseUrl();
        var pageParameterName = metadata.PageParameterName;
        var startingPageIndex = metadata.StartingPageIndex;
        var limit = metadata.Limit;
        var headers = metadata.Headers;
        var jsonObjectNavigationToArray = metadata.JsonObjectNavigationToArray;
        var arrayMayNotExist = metadata.ArrayMayNotExist;
        var jsonObjectNavigationToUrl = metadata.JsonObjectNavigationToUrl;
        var delay = metadata.Delay;
        tags ??= ExtractTagsFromUrl(CurrentUrl);
        tags = Uri.UnescapeDataString(tags);
        var dirName = $"[{siteName}] " + tags.Remove("+").Remove("tags=");
        var session = RateLimitingHandler.CreateClient();
        if (headers is not null)
        {
            foreach (var (key, value) in headers)
            {
                session.DefaultRequestHeaders.Add(key, value);
            }
        }

        var querySeparator = baseUrl[^1] == '&' || baseUrl[^1] == '?' ? "" : "&";

        var requestUrl = $"{baseUrl}{querySeparator}limit={limit}&{pageParameterName}={startingPageIndex}&{tags}";
        Logger.Debug("Request URL: {RequestUrl}", requestUrl);
        var response = await session.GetAsync(requestUrl, cancellationToken);
        JsonNode? json;
        if (!response.IsSuccessStatusCode)
        {
            var solution = await FlareSolverrManager.GetSiteSolution(requestUrl, cancellationToken: cancellationToken);
            var rawJson = solution.Response;
            var start = rawJson.IndexOf('[');
            var end = rawJson.LastIndexOf(']');
            rawJson = rawJson[start..(end + 1)];
            json = JsonSerializer.Deserialize<JsonNode>(rawJson);
        }
        else
        {
            try
            {
                json = await response.Content.ReadFromJsonAsync<JsonNode>(cancellationToken: cancellationToken);
            }
            catch (JsonException e) when (e.Message.StartsWith("The input does not contain any JSON tokens."))
            {
                Logger.Debug("Failed to deserialize json due to empty response");
                return RipInfo.Empty;
            }
        }

        Logger.Debug("Got Response");
        if (json is null)
        {
            throw new RipperException("Failed to deserialize json");
        }

        if (jsonObjectNavigationToArray is not null)
        {
            json = GetUrlArray(json, jsonObjectNavigationToArray, arrayMayNotExist);
        }

        Logger.Debug("Got Json Array");
        var data = json.AsArray();
        //Logger.Debug("Data: {@Data}", data);
        var images = new List<StringFileLinkWrapper>();
        var stopAtKnown = UpdateContext?.Strategy == GalleryUpdateStrategy.NewItemsOnly && !HasCustomOrder(tags);
        var pid = startingPageIndex + 1;
        while (true)
        {
            // Extract URLs from the last page
            Logger.Debug("Parsing page {PageNumber}", pid);
            var pageKeys = new List<string>();
            foreach (var post in data)
            {
                if (post is null || GetUrl(post, jsonObjectNavigationToUrl) is not { } url)
                {
                    continue;
                }

                images.Add(url);
                // Keyed by FileLink.Url, which RipInfo normalizes from the raw URL
                var linkUrl = FileLink.WithDownloadResolvedFilename(url, FilenameScheme).Url;
                var key = post["id"]?.ToString() is { Length: > 0 } postId ? GetItemKey(site, postId) : linkUrl;
                _itemKeys.TryAdd(linkUrl, key);
                pageKeys.Add(key);
            }

            if (data.Count < limit)
            {
                break;
            }

            // Newest first, so once a whole page was ripped before, the rest were too. Older posts tagged since the
            // last rip are past this point, so only a full diff finds them
            if (stopAtKnown && pageKeys.Count > 0 && pageKeys.All(UpdateContext!.IsKnown))
            {
                Logger.Information("Reached posts ripped before on {SiteName}; stopping", siteName);
                break;
            }

            // Fetch the next page
            var pageUrl = $"{baseUrl}{querySeparator}limit={limit}&{pageParameterName}={pid}&{tags}";
            Logger.Debug("Fetching next page: {PageUrl}", pageUrl);
            response = await session.GetAsync(pageUrl, cancellationToken);
            #if DEBUG
            var responseText = await response.Content.ReadAsStringAsync(cancellationToken);
            #endif
            json = await response.Content.ReadFromJsonAsync<JsonNode>(cancellationToken: cancellationToken);
            if (jsonObjectNavigationToArray is not null)
            {
                json = GetUrlArray(json!, jsonObjectNavigationToArray, arrayMayNotExist);
            }

            data = json!.AsArray();
            pid++;

            if (delay > 0)
            {
                await Task.Delay(delay, cancellationToken);
            }
        }

        return await RipInfo.FromUrlListAsync(images, dirName, FilenameScheme);
    }

    /// <summary>Whether the tags sort results other than newest first (e.g. <c>order:score</c>, <c>sort:score</c>).</summary>
    public static bool HasCustomOrder(string tags) =>
        tags.Contains("order:", StringComparison.OrdinalIgnoreCase) ||
        tags.Contains("sort:", StringComparison.OrdinalIgnoreCase);

    private static string? GetUrl(JsonNode json, string[] jsonNavigation)
    {
        json = jsonNavigation.Aggregate(json, (current, nav) => current[nav]!);
        var url = json.Deserialize<string>();

        return url;
    }

    private static JsonNode GetUrlArray(JsonNode json, string[] jsonNavigation, bool arrayMayNotExist)
    {
        foreach (var name in jsonNavigation)
        {
            if (json[name] is null)
            {
                if (arrayMayNotExist)
                {
                    return new JsonArray();
                }

                throw new RipperException($"Failed to find json object: {name}");
            }

            json = json[name]!;
        }

        return json;
    }

    /// <summary>
    ///     Extracts tags from a booru-like URL. Tags will have the format "tags=tag1+tag2+tag3"
    /// </summary>
    /// <param name="url">The URL to extract tags from</param>
    /// <returns>A string containing the tags</returns>
    public static string ExtractTagsFromUrl(string url)
    {
        var tags = BooruRegex().Match(url).Groups[1].Value;
        return tags.IsNullOrEmpty() ? throw new RipperException("Failed to extract tags from URL") : tags;
    }

    [GeneratedRegex("(tags=[^&]+)")]
    private static partial Regex BooruRegex();
}