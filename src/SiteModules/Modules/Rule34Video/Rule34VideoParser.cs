using HtmlAgilityPack;
using NicheImageRipper.Sdk.Common.ExtensionMethods;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.Exceptions;
using NicheImageRipper.Sdk.SiteParsing;
using NicheImageRipper.Sdk.Utility;
using WebDriver = NicheImageRipper.Sdk.Driver.WebDriver;

namespace NicheImageRipper.SiteModules.Modules.Rule34Video;

public class Rule34VideoParser : HtmlParser, IHtmlParser, IUpdatableHtmlParser
{
    public static string ParserName => "rule34video";
    public static string[] SupportedUrls => ["https://rule34video.com/"];

    // Videos are only added, so an update only loads the pages of videos not ripped yet. A full diff loads them all
    // again, to also catch removed or reordered videos.
    public static GalleryUpdateStrategy DefaultUpdateStrategy => GalleryUpdateStrategy.NewItemsOnly;

    public static GalleryUpdateStrategy[] SupportedUpdateStrategies =>
        [GalleryUpdateStrategy.NewItemsOnly, GalleryUpdateStrategy.FullDiff];

    // Model and member pages list videos newest first
    public NewItemPlacement NewItemPlacement => NewItemPlacement.Start;
    public GalleryUpdateContext? UpdateContext { get; set; }

    /// <summary>Item keys of the links the last <see cref="Parse"/> returned, by URL.</summary>
    private readonly Dictionary<string, string> _itemKeys = [];

    // Skips the age verification popup
    private static readonly List<Dictionary<string, string>> RequestCookies =
    [
        new() { ["name"] = "kt_rt_popAccess", ["value"] = "1" }
    ];

    public Rule34VideoParser(WebDriver driver, Dictionary<string, string> requestHeaders,
                             FilenameScheme filenameScheme = FilenameScheme.Original) : base(driver, requestHeaders,
        IHtmlParser.GetFilenameScheme<Rule34VideoParser>(filenameScheme))
    {
    }

    /// <summary>
    ///     Parses  the HTML for rule34video.com and extracts the relevant information necessary for downloading images from the site
    /// </summary>
    /// <returns>A RipInfo object containing the image links and the directory name</returns>
    public override async Task<RipInfo> Parse(CancellationToken cancellationToken = default)
    {
        _itemKeys.Clear();
        var soup = await SolveParse(cookies: RequestCookies, cancellationToken: cancellationToken);
        string dirName;
        List<StringFileLinkWrapper> files;
        if (CurrentUrl.Contains("/model/"))
        {
            dirName = soup.SelectSingleNodeOrThrow("//div[@class='title']").InnerText;
            files = await GetVideoForModel(soup, cancellationToken);
        }
        else if (CurrentUrl.Contains("/members/"))
        {
            dirName = soup.SelectSingleNodeOrThrow("//h1[@id='rdp-name']").InnerText;
            files = await GetVideoForMember(soup, cancellationToken);
        }
        else if (CurrentUrl.Contains("/video/"))
        {
            files = [];
            var key = GetVideoKey(CurrentUrl);
            (var downloadLink, dirName) = await GetVideoDownloadUrl(soup: soup, cancellationToken: cancellationToken);
            var fileLink = FileLink.WithFilename(downloadLink, $"{dirName}.mp4", FilenameScheme);
            // A URL seen before keeps its first key, as RipInfo only keeps the first of repeated URLs
            _itemKeys.TryAdd(fileLink.Url, key);
            files.Add(fileLink);
        }
        else if (CurrentUrl.Contains("/search/"))
        {
            dirName = soup.SelectSingleNodeOrThrow("//h1[@class='title']").ChildNodes[0].InnerText;
            files = await GetVideoForSearch(soup, cancellationToken);
        }
        else
        {
            throw new RipperException("Unknown page type: " + CurrentUrl);
        }

        var cookieJar = Driver.GetCookieJar();
        var cookies = cookieJar.AllCookies.GroupBy(c => c.Name).ToDictionary(g => g.Key, g => g.First().Value);
        var cookieString = cookies.Select(kvp => $"{kvp.Key}={kvp.Value}").Join("; ");
        RequestHeaders[RequestHeaderKeys.Cookie] = cookieString;
        return await RipInfo.FromUrlListAsync(files, dirName, FilenameScheme);
    }

    private Task<List<StringFileLinkWrapper>> GetVideoForSearch(HtmlNode soup, CancellationToken cancellationToken)
    {
        return GetVideoForPage(soup, "//div[@id='custom_list_videos_videos_list_search_items']", cancellationToken);
    }

    private Task<List<StringFileLinkWrapper>> GetVideoForModel(HtmlNode soup, CancellationToken cancellationToken)
    {
        return GetVideoForPage(soup, "//div[@id='custom_list_videos_common_videos_items']", cancellationToken);
    }
    
    private Task<List<StringFileLinkWrapper>> GetVideoForMember(HtmlNode soup, CancellationToken cancellationToken)
    {
        return GetVideoForPage(soup, "//div[@id='list_videos_uploaded_videos_items']", cancellationToken);
    }

    private async Task<List<StringFileLinkWrapper>> GetVideoForPage(HtmlNode soup, string videoXpath,
                                                                    CancellationToken cancellationToken)
    {
        var baseUrl = CurrentUrl;
        var videoPosts = new List<string>();
        var page = 1;
        while (true)
        {
            Logger.Information("Parsing page {Page}", page++);
            var videos = soup.SelectSingleNodeOrThrow(videoXpath)
                             .SelectNodesOrThrow("./div")
                             .Select(div =>
                                  div.SelectSingleNode("./a[@class='ma-thumb js-open-popup']")?.GetHref().DecodeUrl())
                             .Where(s => s is not null);
            videoPosts.AddRange(videos!);

            Logger.Debug("Searching for next button");
            var nextButton = soup.SelectSingleNode("//div[@class='item pager next']/a");
            var nextUrl = nextButton is null ? null : GetNextPageUrl(baseUrl, nextButton);
            if (nextUrl is null)
            {
                Logger.Debug("No more pages found");
                break;
            }

            CurrentUrl = nextUrl;
            soup = await SolveParse(cookies: RequestCookies, cancellationToken: cancellationToken);
        }

        return await ParseVideoPosts(videoPosts, cancellationToken);
    }

    /// <summary>
    ///     Builds the URL of the next page from the pager's next button. The pager is loaded via ajax, so the
    ///     block id and parameters are converted into a KVS async block request.
    /// </summary>
    private static string? GetNextPageUrl(string baseUrl, HtmlNode nextButton)
    {
        var blockId = nextButton.GetAttributeValue("data-block-id", "");
        var parameters = nextButton.GetAttributeValue("data-parameters", "");
        if (blockId == "" || parameters == "")
        {
            var href = nextButton.GetAttributeValue("href", "");
            return href == "" || href.StartsWith('#') ? null : new Uri(new Uri(baseUrl), href).ToString();
        }

        // Parameters are formatted as "key1:value1;key2+key3:value2"
        var query = new List<string>
        {
            "mode=async",
            "function=get_block",
            $"block_id={Uri.EscapeDataString(blockId)}"
        };
        foreach (var parameter in parameters.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = parameter.IndexOf(':');
            if (separator == -1)
            {
                continue;
            }

            var value = Uri.EscapeDataString(parameter[(separator + 1)..]);
            query.AddRange(parameter[..separator].Split('+').Select(key => $"{Uri.EscapeDataString(key)}={value}"));
        }

        var urlWithoutQuery = baseUrl.Split('?')[0].Split('#')[0];
        return $"{urlWithoutQuery}?{query.Join("&")}";
    }

    private async Task<List<StringFileLinkWrapper>> ParseVideoPosts(List<string> videoPosts,
                                                                    CancellationToken cancellationToken)
    {
        var files = new List<StringFileLinkWrapper>();
        var newOnly = UpdateContext?.Strategy == GalleryUpdateStrategy.NewItemsOnly;
        foreach (var post in videoPosts)
        {
            var key = GetVideoKey(post);
            if (newOnly && UpdateContext!.IsKnown(key))
            {
                Logger.Debug("Skipping post {Post}, ripped before", post);
                continue;
            }

            var (downloadLink, title) = await GetVideoDownloadUrl(post: post, cancellationToken: cancellationToken);
            var fileLink = FileLink.WithFilename(downloadLink, $"{title}.mp4", FilenameScheme);
            // A URL seen before keeps its first key, as RipInfo only keeps the first of repeated URLs
            _itemKeys.TryAdd(fileLink.Url, key);
            files.Add(fileLink);
        }

        return files;
    }

    /// <summary>Videos are keyed by id, as download links carry a hash that isn't guaranteed to stay the same.</summary>
    public string GetItemKey(FileLink link) => _itemKeys.GetValueOrDefault(link.Url, link.Url);

    /// <summary>A video's key from its page URL (<c>/video/&lt;id&gt;/&lt;slug&gt;/</c>), or its path if it doesn't match.</summary>
    private static string GetVideoKey(string videoUrl)
    {
        var segments = new Uri(new Uri(SupportedUrls[0]), videoUrl).AbsolutePath
                       .Split('/', StringSplitOptions.RemoveEmptyEntries);
        return segments is ["video", var id, ..] ? $"video:{id}" : $"video:{string.Join('/', segments)}";
    }

    private async Task<(string, string)> GetVideoDownloadUrl(HtmlNode? soup = null, string? post = null,
                                                             CancellationToken cancellationToken = default)
    {
        if (soup is null)
        {
            if (post is null)
            {
                Logger.Error("Either soup or post must be provided");
                throw new ArgumentException("Either soup or post must be provided");
            }

            Logger.Debug("Parsing post: {Post}", post);
            CurrentUrl = post;
            soup = await SolveParse(cookies: RequestCookies, cancellationToken: cancellationToken);
        }

        var title = soup.SelectSingleNodeOrThrow("//h1[@class='title_video']").InnerText;
        /*Logger.Debug("Searching for video info");
        var videoInfo = soup.SelectSingleNodeOrThrow("//div[@id='tab_video_info']");
        Logger.Debug("Searching for downloads");
        var downloads = videoInfo.SelectNodesOrThrow("./div")[^1];
        Logger.Debug("Grabbing download link");*/
        // First link is the highest quality
        var downloadLink = soup.SelectSingleNodeOrThrow("//div[@class='fs-sheet__body vp-sheet__body']/a").GetHref().DecodeUrl();
        return (downloadLink, title);
    }
}
