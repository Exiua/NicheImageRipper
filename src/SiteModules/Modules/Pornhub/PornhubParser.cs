using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Web;
using HtmlAgilityPack;
using NicheImageRipper.Sdk.Common.ExtensionMethods;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.Exceptions;
using NicheImageRipper.Sdk.SiteParsing;
using NicheImageRipper.Sdk.Utility;
using OpenQA.Selenium;


using WebDriver = NicheImageRipper.Sdk.Driver.WebDriver;

namespace NicheImageRipper.SiteModules.Modules.Pornhub;

public partial class PornhubParser : TimeSensitiveHtmlParser, IHtmlParser, INormalizingHtmlParser, IUpdatableHtmlParser
{
    public static string ParserName => "pornhub";
    public static string[] SupportedUrls => ["https://www.pornhub.com/"];

    // Posts are only added, so an update only loads the posts not ripped yet. A full diff loads them all again, to
    // also catch removed ones.
    public static GalleryUpdateStrategy DefaultUpdateStrategy => GalleryUpdateStrategy.NewItemsOnly;

    public static GalleryUpdateStrategy[] SupportedUpdateStrategies =>
        [GalleryUpdateStrategy.NewItemsOnly, GalleryUpdateStrategy.FullDiff];

    // Model and pornstar pages list their uploads newest first
    public NewItemPlacement NewItemPlacement =>
        IsProfileUrl(GivenUrl) ? NewItemPlacement.Start : NewItemPlacement.End;

    public GalleryUpdateContext? UpdateContext { get; set; }

    /// <summary>Item keys of the links the last <see cref="Parse"/> returned, by URL.</summary>
    private readonly Dictionary<string, string> _itemKeys = [];

    protected override int MaxEntriesPerBatch => 25;
    protected override string ParserKey => ParserName;
    public static IReadOnlyList<(string Pattern, UrlMatchKind Kind)> NormalizationPatterns { get; } =
        [("pornhub.com", UrlMatchKind.Contains)];

    private static int MaxParsePostAttempts => Config.GetMaxAttempts();

    /// <summary>Posts parsed before pausing for <see cref="PostBatchPause"/>, to stay under the site's rate limit.</summary>
    private const int PostsPerPause = 50;

    /// <summary>Milliseconds to pause after every <see cref="PostsPerPause"/> posts.</summary>
    private const int PostBatchPause = 5000;

    public PornhubParser(WebDriver driver,  Dictionary<string, string> requestHeaders,
                         FilenameScheme filenameScheme = FilenameScheme.Original) : base(driver, 
        requestHeaders, IHtmlParser.GetFilenameScheme<PornhubParser>(filenameScheme))
    {
    }

    /// <summary>
    ///     Parses the HTML for pornhub.com and extracts the relevant information necessary for downloading images from the site
    /// </summary>
    /// <returns>A RipInfo object containing the image links and the directory name</returns>
    public override async Task<RipInfo> Parse(CancellationToken cancellationToken = default)
    {
        var cookies = Config.GetSiteConfig(ParserName)?.Cookies ?? [];
        if (cookies.Length == 0)
        {
            throw new RipperException(
                $"No cookies found for {ParserName}. Please provide a valid cookie in the configuration.");
        }

        var cookie = cookies[0];
        var cookieJar = Driver.GetCookieJar();
        cookieJar.AddCookie(new Cookie("il", cookie));
        cookieJar.AddCookie(new Cookie("accessAgeDisclaimerPH", "1"));
        cookieJar.AddCookie(new Cookie("adBlockAlertHidden", "1"));
        Driver.Refresh();
        _itemKeys.Clear();
        var soup = await Soupify(cancellationToken: cancellationToken);
        string dirName;
        List<StringFileLinkWrapper> images;
        if (IsProfileUrl(CurrentUrl))
        {
            dirName = soup.SelectSingleNodeOrThrow("//h1[@itemprop='name']").InnerText;
            // Always listed again: a stored list is from an earlier rip, so it would hide every post added since
            var posts = await GetLinks(cancellationToken);
            images = [];
            var cachePosts = new List<string>();
            var newOnly = UpdateContext?.Strategy == GalleryUpdateStrategy.NewItemsOnly;
            foreach (var (i, post)in posts.Enumerate())
            {
                if (newOnly && IsKnownPost(post))
                {
                    Logger.Debug("Skipping post {post}, ripped before", post);
                    continue;
                }

                for (var attempt = 0;; attempt++)
                {
                    try
                    {
                        Logger.Information("Parsing post {i}/{totalPosts}: {post}", i + 1, posts.Count, post);
                        soup = await Soupify(post, cancellationToken: cancellationToken);
                        var (postImages, _, extraPosts) = await PornhubLinkExtractor(soup, cancellationToken);
                        var imagePosts = extraPosts ?? [post];
                        cachePosts.AddRange(imagePosts);
                        RecordKeys(postImages, imagePosts);
                        images.AddRange(postImages);
                        if (i % PostsPerPause == 0)
                        {
                            await Sleep(PostBatchPause, cancellationToken);
                        }

                        break;
                    }
                    catch (ElementNotFoundException)
                    {
                        Logger.Warning("Element not found while parsing post {post}", post);
                        await Sleep(UiSettleDelay, cancellationToken);
                    }
                    catch (WebDriverException e)when (e.Message.EndsWith("timed out after 60 seconds."))
                    {
                        Logger.Warning("Timeout while parsing post {post}", post);
                        WebDriver.RegenerateDriver();
                        await Sleep(UiSettleDelay, cancellationToken);
                    }
                    catch (WebDriverException e)
                    {
                        Logger.Warning(e, "Unexpected WebDriverException while parsing post {post}", post);
                        if (attempt >= MaxParsePostAttempts - 1)
                        {
                            throw;
                        }

                        await Sleep(UiSettleDelay, cancellationToken);
                    }
                }
            }

            // Albums are replaced with each individual photo link
            StoreRefreshLinks(images, cachePosts);
        }
        else
        {
            var pageUrl = CurrentUrl;
            var (tempImages, dir, extraPosts) = await PornhubLinkExtractor(soup, cancellationToken);
            images = tempImages;
            dirName = dir;
            RecordKeys(images, extraPosts ?? [pageUrl]);
            if (extraPosts is not null)
            {
                StoreRefreshLinks(images, extraPosts);
            }
        }

        return await RipInfo.FromUrlListAsync(images, dirName, FilenameScheme);
    }

    // albums should never be passed to this method
    protected override async Task<string> UpdateLink(string link, CancellationToken cancellationToken = default)
    {
        var soup = await Soupify(link, cancellationToken: cancellationToken);
        var (images, _, _) = await PornhubLinkExtractor(soup, cancellationToken);
        return images[0];
    }

    /// <summary>
    ///     Posts are keyed by their id (<c>video:&lt;viewkey&gt;</c>, <c>photo:&lt;id&gt;</c>, <c>gif:&lt;id&gt;</c>),
    ///     as file links are signed and expire.
    /// </summary>
    public string GetItemKey(FileLink link) => _itemKeys.GetValueOrDefault(link.Url, link.Url);

    private static bool IsProfileUrl(string url) => url.Contains("/model/") || url.Contains("/pornstar/");

    /// <summary>A post's key from its URL, or its path if it isn't a known post type.</summary>
    private static string GetPostKey(string postUrl)
    {
        var viewKey = PornhubViewKeyRegex().Match(postUrl);
        if (viewKey.Success)
        {
            return $"video:{viewKey.Groups[1].Value}";
        }

        var segments = new Uri(new Uri(SupportedUrls[0]), postUrl).AbsolutePath
                       .Split('/', StringSplitOptions.RemoveEmptyEntries);
        return segments is [var kind, var id, ..] ? $"{kind}:{id}" : $"post:{string.Join('/', segments)}";
    }

    /// <summary>Whether a post was ripped before. Albums never are, as only their photos are items.</summary>
    private bool IsKnownPost(string postUrl) => UpdateContext?.IsKnown(GetPostKey(postUrl)) ?? false;

    /// <summary>The URL a link's <see cref="FileLink"/> will have.</summary>
    private static string GetLinkUrl(StringFileLinkWrapper link)
    {
        if (link.IsFileLink)
        {
            return link.FileLink.Url;
        }

        var url = HttpUtility.HtmlDecode(link.Url.Trim()).Replace("\n", "");
        return url.StartsWith("//") ? $"https:{url}" : url;
    }

    /// <summary>
    ///     Records the keys of the links from <paramref name="posts"/>, matched by position. A URL seen before keeps its
    ///     first key, as RipInfo only keeps the first of repeated URLs.
    /// </summary>
    private void RecordKeys(List<StringFileLinkWrapper> links, IReadOnlyList<string> posts)
    {
        for (var i = 0; i < links.Count && i < posts.Count; i++)
        {
            _itemKeys.TryAdd(GetLinkUrl(links[i]), GetPostKey(posts[i]));
        }
    }

    /// <summary>
    ///     Stores the posts to refresh expired links from. <see cref="TimeSensitiveHtmlParser.UpdateLinks"/> matches
    ///     them to the links being downloaded by position, and only the first link of each URL and of each item key
    ///     is downloaded (minus, on an update rip, the items ripped before), so only those links' posts are stored.
    /// </summary>
    private void StoreRefreshLinks(List<StringFileLinkWrapper> links, List<string> posts)
    {
        var seenUrls = new HashSet<string>();
        var seenKeys = new HashSet<string>();
        var stored = new List<string>();
        for (var i = 0; i < links.Count && i < posts.Count; i++)
        {
            if (!seenUrls.Add(links[i].ToString()))
            {
                continue;
            }

            var linkUrl = GetLinkUrl(links[i]);
            var key = _itemKeys.GetValueOrDefault(linkUrl, linkUrl);
            if (seenKeys.Add(key) && !(UpdateContext?.IsKnown(key) ?? false))
            {
                stored.Add(posts[i]);
            }
        }

        TimeSensitiveParserStateManager.StoreLinks(ParserKey, GivenUrl, stored);
    }

    private async Task<List<string>> GetLinks(CancellationToken cancellationToken = default)
    {
        List<string> posts = [];
        var baseUrl = CurrentUrl.Split("/")[..5].Join("/");
        var soup = await Soupify($"{baseUrl}/photos/public", cancellationToken: cancellationToken);
        var postNodes = soup.SelectNodes("//ul[@id='moreData']//a");
        if (postNodes is not null)
        {
            posts.AddRange(postNodes.Select(postNode => $"https://www.pornhub.com{postNode.GetHref()}"));
        }

        soup = await Soupify($"{baseUrl}/gifs/video", cancellationToken: cancellationToken);
        postNodes = soup.SelectNodes("//ul[@id='moreData']//a");
        if (postNodes is not null)
        {
            posts.AddRange(postNodes.Select(postNode => $"https://www.pornhub.com{postNode.GetHref()}"));
        }

        soup = await Soupify($"{baseUrl}/videos", cancellationToken: cancellationToken);
        postNodes = soup.SelectNodes("//ul[@id='uploadedVideosSection']//a");
        if (postNodes is not null)
        {
            posts.AddRange(postNodes.Select(postNode => $"https://www.pornhub.com{postNode.GetHref()}"));
        }

        while (true)
        {
            postNodes = soup.SelectNodes("//ul[@id='mostRecentVideosSection']//a");
            if (postNodes is null)
            {
                break;
            }

            var pagePosts = postNodes.Select(postNode => $"https://www.pornhub.com{postNode.GetHref()}").ToList();
            posts.AddRange(pagePosts);
            // The list is newest first, so once a whole page was ripped before, so was everything after it
            var pageVideos = pagePosts.Where(post => post.Contains("view_video")).ToList();
            if (UpdateContext?.Strategy == GalleryUpdateStrategy.NewItemsOnly && pageVideos.Count > 0 &&
                pageVideos.All(IsKnownPost))
            {
                Logger.Debug("Stopping at a page of videos ripped before");
                break;
            }

            var nextPage = soup.SelectSingleNode("//li[@class='page_next omega']");
            if (nextPage is null)
            {
                break;
            }

            var nextPageUrl = nextPage.SelectSingleNodeOrThrow("./a").GetHref();
            soup = await Soupify($"https://www.pornhub.com{nextPageUrl}", cancellationToken: cancellationToken);
        }

        posts = posts.Where(post =>
            !post.Contains("/channels/") && !post.Contains("/pornstar/") && !post.Contains("/model/")).ToList();
        return posts;
    }

    private async Task<(List<StringFileLinkWrapper> images, string dirName, List<string>? extraPosts)>
        PornhubLinkExtractor(HtmlNode soup, CancellationToken cancellationToken = default)
    {
        // First parse may have expired links as we need to get number of links per post
        //  This mainly is due to albums as videos and gifs only have one link per post
        string dirName;
        List<StringFileLinkWrapper> files;
        List<string>? extraPosts = null;
        if (CurrentUrl.Contains("view_video"))
        {
            Logger.Debug("Parsing video page");
            dirName = soup.SelectSingleNodeOrThrow("//h1[@class='title']").SelectSingleNodeOrThrow(".//span").InnerText;
            var player = soup.SelectSingleNodeOrThrow("//div[@id='player']").SelectSingleNodeOrThrow(".//script");
            var js = player.InnerText;
            js = js.Split("var ")[1];
            var start = js.IndexOf('{');
            var rawJson = JsonUtility.ExtractJsonObject(js[start..]);
            var jsonData = JsonSerializer.Deserialize<PlayerConfig>(rawJson);
            var highestQuality = 0;
            var highestQualityUrl = "";
            foreach (var definition in jsonData!.MediaDefinitions)
            {
                // Adaptive (HLS) definitions list several qualities and are skipped
                if (definition.Quality is null)
                {
                    continue;
                }

                var quality = definition.Quality.ParseInt();
                if (quality > highestQuality)
                {
                    highestQuality = quality;
                    highestQualityUrl = definition.VideoUrl;
                }
            }

            var fileLink = FileLink.WithFilename(highestQualityUrl, $"{dirName}.mp4", FilenameScheme,
                filenameCleaning: FilenameCleaning.Full, linkInfo: LinkInfo.ObfuscatedM3U8,
                referer: "https://pornhub.com/");
            files = [fileLink];
        }
        else if (CurrentUrl.Contains("/album/"))
        {
            Logger.Debug("Parsing album page");
            await LazyLoad(scrollBy: true, cancellationToken: cancellationToken);
            soup = await Soupify(cancellationToken: cancellationToken);
            dirName = soup.SelectSingleNodeOrThrow("//h1[@class='photoAlbumTitleV2']").InnerText.Trim();
            var posts = soup.SelectSingleNodeOrThrow("//ul[@class='photosAlbumsListing albumViews preloadImage']")
                            .SelectNodesOrThrow(".//a").Select(a => "https://www.pornhub.com" + a.GetHref()).ToList();
            if (UpdateContext?.Strategy == GalleryUpdateStrategy.NewItemsOnly)
            {
                posts = posts.Where(post => !IsKnownPost(post)).ToList();
            }

            files = [];
            foreach (var post in posts)
            {
                var url = await ExtractPhoto(post, cancellationToken);
                files.Add(url);
            }

            extraPosts = posts;
        }
        else if (CurrentUrl.Contains("/photo/"))
        {
            dirName = CurrentUrl.Split("/")[4];
            var url = await ExtractPhoto(cancellationToken: cancellationToken);
            files = [url];
        }
        else if (CurrentUrl.Contains("/gif/"))
        {
            Logger.Debug("Parsing gif page");
            dirName = soup.SelectSingleNode("//div[@class='gifTitle']/h1")?.InnerText ?? "";
            if (dirName == "")
            {
                var id = CurrentUrl.Split("/")[4];
                dirName = $"Pornhub Gif {id}";
            }

            await WaitForElement("//video[@id='gifWebmPlayer']/source", timeout: LongElementTimeout,
                cancellationToken: cancellationToken);
            soup = await Soupify(cancellationToken: cancellationToken);
            var url = soup.SelectSingleNodeOrThrow("//video[@id='gifWebmPlayer']/source").GetSrc();
            files = [url];
        }
        else
        {
            throw new RipperException($"Unknown url: {CurrentUrl}");
        }

        return (files, dirName, extraPosts);
    }

    private async Task<string> ExtractPhoto(string post = "", CancellationToken cancellationToken = default)
    {
        HtmlNode soup;
        if (post != "")
        {
            soup = await Soupify(post, xpath: "//div[@id='photoImageSection']//img|//video[@class='centerImageVid']",
                cancellationToken: cancellationToken);
        }
        else
        {
            soup = await Soupify(xpath: "//div[@id='photoImageSection']//img|//video[@class='centerImageVid']",
                cancellationToken: cancellationToken);
        }

        var imageNode = soup.SelectSingleNode("//div[@id='photoImageSection']//img");
        var url = imageNode is not null
            ? imageNode.GetSrc()
            : soup.SelectSingleNodeOrThrow("//video[@class='centerImageVid']/source").GetSrc();
        return url;
    }
    
    private class PlayerConfig
    {
        [JsonPropertyName("mediaDefinitions")]
        public List<MediaDefinition> MediaDefinitions { get; set; } = null!;
    }

    private class MediaDefinition
    {
        /// <summary>A single quality, or null when the definition lists several (an array).</summary>
        [JsonPropertyName("quality")]
        [JsonConverter(typeof(SingleQualityConverter))]
        public string? Quality { get; set; }

        [JsonPropertyName("videoUrl")]
        public string VideoUrl { get; set; } = null!;
    }

    private class SingleQualityConverter : JsonConverter<string?>
    {
        public override bool HandleNull => true;

        public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.StartArray)
            {
                reader.Skip();
                return null;
            }

            return reader.GetString();
        }

        public override void Write(Utf8JsonWriter writer, string? value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value);
    }

    // SiteModules.Modules.Pornhub.PornhubParser
    public static string NormalizeUrl(string url)
    {
        if (url.Contains("view_video"))
        {
            var id = PornhubViewKeyRegex().Match(url).Groups[1].Value;
            return $"https://www.pornhub.com/view_video.php?viewkey={id}";
        }

        var urlParts = url.Split('/');
        return urlParts[..5].Join('/').Split('?')[0];
    }
    
    [GeneratedRegex("viewkey=([0-9a-z]+)")]
    private static partial Regex PornhubViewKeyRegex();
}