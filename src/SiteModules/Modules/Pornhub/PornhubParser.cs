using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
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

public partial class PornhubParser : TimeSensitiveHtmlParser, IHtmlParser, INormalizingHtmlParser
{
    public static string ParserName => "pornhub";
    public static string[] SupportedUrls => ["https://www.pornhub.com/"];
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
        var soup = await Soupify(cancellationToken: cancellationToken);
        string dirName;
        List<StringFileLinkWrapper> images;
        if (CurrentUrl.Contains("/model/") || CurrentUrl.Contains("/pornstar/"))
        {
            dirName = soup.SelectSingleNodeOrThrow("//h1[@itemprop='name']").InnerText;
            var posts = TimeSensitiveParserStateManager.GetLinks(ParserKey, GivenUrl);
            if (posts is null)
            {
                posts = await GetLinks(cancellationToken);
                TimeSensitiveParserStateManager.StoreLinks(ParserKey, GivenUrl, posts);
            }

            images = [];
            var cachePosts = new List<string>();
            foreach (var (i, post)in posts.Enumerate())
            {
                for (var attempt = 0;; attempt++)
                {
                    try
                    {
                        Logger.Information("Parsing post {i}/{totalPosts}: {post}", i + 1, posts.Count, post);
                        soup = await Soupify(post, cancellationToken: cancellationToken);
                        var (postImages, _, extraPosts) = await PornhubLinkExtractor(soup, cancellationToken);
                        if (extraPosts is not null)
                        {
                            cachePosts.AddRange(extraPosts);
                        }
                        else
                        {
                            cachePosts.Add(post);
                        }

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

            // Allows replacement of albums with each individual photo link
            if (cachePosts.Count > posts.Count)
            {
                TimeSensitiveParserStateManager.StoreLinks(ParserKey, GivenUrl, cachePosts);
            }
        }
        else
        {
            var (tempImages, dir, extraPosts) = await PornhubLinkExtractor(soup, cancellationToken);
            images = tempImages;
            dirName = dir;
            if (extraPosts is not null)
            {
                TimeSensitiveParserStateManager.StoreLinks(ParserKey, GivenUrl, extraPosts);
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

            posts.AddRange(postNodes.Select(postNode => $"https://www.pornhub.com{postNode.GetHref()}"));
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