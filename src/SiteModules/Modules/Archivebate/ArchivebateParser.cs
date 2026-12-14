using System.Text.RegularExpressions;
using System.Web;
using HtmlAgilityPack;
using NicheImageRipper.Sdk.Cache;
using NicheImageRipper.Sdk.Common.ExtensionMethods;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.SiteParsing;
using NicheImageRipper.Sdk.Utility;
using OpenQA.Selenium;
using WebDriver = NicheImageRipper.Sdk.Driver.WebDriver;

namespace NicheImageRipper.SiteModules.Modules.Archivebate;
public partial class ArchivebateParser : HtmlParser, IHtmlParser, ICacheOwner, IUpdatableHtmlParser
{
    private const string CachePath = "archivebateCache.json";
    private const int MaxConcurrentDownloads = 30;
    public static string ParserName => "archivebate";
    public static string[] SupportedUrls => ["https://www.archivebate.com/", "https://archivebate.com/", "https://archivebate.cc/"];

    // Videos are only added, so an update only loads the posts not ripped yet. A full diff loads every post again,
    // to also catch removed videos.
    public static GalleryUpdateStrategy DefaultUpdateStrategy => GalleryUpdateStrategy.NewItemsOnly;

    public static GalleryUpdateStrategy[] SupportedUpdateStrategies =>
        [GalleryUpdateStrategy.NewItemsOnly, GalleryUpdateStrategy.FullDiff];

    // Profiles list posts newest first
    public NewItemPlacement NewItemPlacement => NewItemPlacement.Start;
    public GalleryUpdateContext? UpdateContext { get; set; }

    /// <summary>Item keys of the links the last <see cref="Parse"/> returned, by URL.</summary>
    private readonly Dictionary<string, string> _itemKeys = [];

    private static readonly Uri UrlBase = new("https://localhost/");

    public ArchivebateParser(WebDriver driver,  Dictionary<string, string> requestHeaders, FilenameScheme filenameScheme = FilenameScheme.Original) : base(driver,  requestHeaders, IHtmlParser.GetFilenameScheme<ArchivebateParser>(filenameScheme))
    {
    }

    /// <summary>
    ///     Parses the HTML for archivebate.com and extracts the relevant information necessary for downloading images from the site
    /// </summary>
    /// <returns>A RipInfo object containing the image links and the directory name</returns>
    public override async Task<RipInfo> Parse(CancellationToken cancellationToken = default)
    {
        _itemKeys.Clear();
        var verifyButton = Driver.FindElement(By.Id("verify"));
        Driver.Click(verifyButton);
        var soup = await Soupify(cancellationToken: cancellationToken);
        string dirName;
        var images = new List<StringFileLinkWrapper>();
        if (CurrentUrl.Contains("/profile/"))
        {
            var profileName = CurrentUrl.Split("/")[4];
            soup = await Soupify(xpath: "//p[@class='mt-3 text-white mb-0']", cancellationToken: cancellationToken);
            dirName = soup.SelectSingleNodeOrThrow("//p[@class='mt-3 text-white mb-0']").InnerText;
            List<string> posts;
            // The cached list is from an earlier rip, so it would hide every post added since
            if (UpdateContext is null && File.Exists(CachePath))
            {
                Logger.Information("Using cached post URLs from {CachePath}", CachePath);
                var temp = JsonUtility.Deserialize<Dictionary<string, List<string>>>(CachePath);
                if (temp is null)
                {
                    posts = await GetPageUrls(soup, profileName);
                }
                else
                {
                    if (temp.TryGetValue(profileName, out var p))
                    {
                        posts = p;
                    }
                    else
                    {
                        posts = await GetPageUrls(soup, profileName);
                    }
                }
            }
            else
            {
                posts = await GetPageUrls(soup, profileName);
            }

            var newOnly = UpdateContext?.Strategy == GalleryUpdateStrategy.NewItemsOnly;
            foreach (var(i, post)in posts.Enumerate())
            {
                var key = GetPostKey(post);
                if (newOnly && UpdateContext!.IsKnown(key))
                {
                    Logger.Debug("Skipping post {Url}, ripped before", post);
                    continue;
                }

                Logger.Information("Parsing post {Current} of {Total}: {Url}", i + 1, posts.Count, post);
                CurrentUrl = post;
                await Task.Delay(UiSettleDelay, cancellationToken);
                await WaitForElement("//iframe[@class='ab-rounded video-frame']", cancellationToken: cancellationToken);
                var url = await GetVideoUrl(cancellationToken);
                if (!url.IsNullOrEmpty())
                {
                    RecordKey(url, key);
                    images.Add(url);
                }
            }
        }
        else
        {
            var title = soup.SelectSingleNodeOrThrow("//div[@class='info']/p").ChildNodes[0].InnerText;
            title = CompactSpaces(title);
            var performer = soup.SelectSingleNodeOrThrow("//div[@class='info d-flex align-items-center']//a").InnerText;
            dirName = $"{performer} - {title}";
            var key = GetPostKey(CurrentUrl);
            var url = await GetVideoUrl(cancellationToken);
            if (!url.IsNullOrEmpty())
            {
                RecordKey(url, key);
                images.Add(url);
            }

            Driver.SwitchTo().DefaultContent();
        }

        // Url used for the webdriver must be the same as the one used for downloading the video, otherwise it will 403
        return await RipInfo.FromUrlListAsync(images, dirName, FilenameScheme, referer: null, maxConcurrentDownloads: MaxConcurrentDownloads);
    }

    /// <summary>Videos are keyed by their post, as the player's video URLs aren't permanent.</summary>
    public string GetItemKey(FileLink link) => _itemKeys.GetValueOrDefault(link.Url, link.Url);

    /// <summary>A post's key from its URL: the path, so it survives a change of domain.</summary>
    private static string GetPostKey(string postUrl) => $"video:{new Uri(UrlBase, postUrl).AbsolutePath.Trim('/')}";

    /// <summary>Records a video URL's key under the URL its <see cref="FileLink"/> will have. A URL seen before keeps
    /// its first key, as RipInfo only keeps the first of repeated URLs.</summary>
    private void RecordKey(string url, string key) => _itemKeys.TryAdd(HttpUtility.HtmlDecode(url.Trim()), key);

    private async Task<List<string>> GetPageUrls(HtmlNode soup, string profileName)
    {
        Logger.Information("Getting all post URLs");
        var posts = new List<string>();
        var pageCount = 1;
        while (true)
        {
            Logger.Information("Parsing page {PageCount}", pageCount);
            pageCount++;
            var p = soup.SelectSingleNodeOrThrow("//div[@class='ab_grid']").SelectNodesOrThrow("./section").Select(section => section.SelectSingleNodeOrThrow(".//a").GetHref());
            posts.AddRange(p);
            var pagination = soup.SelectSingleNode("//div[not(@class)]/ul[@class='pagination']");
            if (pagination is null)
            {
                break;
            }

            var nextButton = pagination.SelectNodesOrThrow("./li")[^1];
            var nextButtonClass = nextButton.GetAttributeValue("class");
            if (nextButtonClass.Contains("disabled"))
            {
                break;
            }

            var nextLink = nextButton.SelectSingleNodeOrThrow("./a").GetHref();
            soup = await Soupify(nextLink, xpath: "//div[@class='ab_grid']/section//a");
        }

        var cache = new Dictionary<string, List<string>>
        {
            [profileName] = posts
        };
        JsonUtility.Serialize(CachePath, cache);
        return posts;
    }

    private async Task<string> GetVideoUrl(CancellationToken cancellationToken = default)
    {
        var iframe = Driver.TryFindElement(By.XPath("//iframe[@class='ab-rounded video-frame']"));
        if (iframe is null)
        {
            var h4 = Driver.TryFindElement(By.XPath("//h4"));
            if (h4?.Text.Contains("This video has been") ?? false)
            {
                Logger.Information("Video has been deleted");
                return "";
            }

            Logger.Warning("Iframe not found, video probably unavailable");
            return "";
        }

        Driver.SwitchTo().Frame(iframe);
        while (true)
        {
            try
            {
                var overlays = Driver.FindElements(By.XPath("//div[not(@class) and @style and not(@id)]"));
                foreach (var overlay in overlays)
                {
                    Driver.RemoveElement(overlay);
                }

                break;
            }
            catch (StaleElementReferenceException)
            {
                await Sleep(UiSettleDelay, cancellationToken);
            }
        }

        var maxAttempts = Config.GetMaxAttempts();
        await Task.Delay(UiSettleDelay, cancellationToken);
        IWebElement? video = null;
        for (var attempt = 0; attempt < maxAttempts; attempt++)
        {
            var playButton = Driver.TryFindElement(By.XPath("//button[@class='vjs-big-play-button']"));
            if (playButton is null)
            {
                var h2 = Driver.TryFindElement(By.XPath("//h2"));
                if (h2?.Text.Contains("WE ARE SORRY") ?? false)
                {
                    Logger.Information("Video is unavailable");
                    return "";
                }

                var videoJs = Driver.TryFindElement(By.XPath("//div[@id='videojs']"));
                if (videoJs is null)
                {
                    if (attempt == maxAttempts - 1)
                    {
                        Logger.Warning("VideoJS container not found, video probably unavailable");
                        return "";
                    }

                    await Task.Delay(Config.GetRetryDelay(), cancellationToken);
                    continue;
                }

                var classes = videoJs.GetAttribute("class")!;
                if (!classes.Contains("vjs-playing"))
                {
                    if (attempt == maxAttempts - 1)
                    {
                        Logger.Warning("Play button not found, video probably unavailable");
                        return "";
                    }

                    await Task.Delay(Config.GetRetryDelay(), cancellationToken);
                    continue;
                }
            // Video is already playing
            }
            else
            {
                try
                {
                    playButton.Click();
                }
                catch (ElementNotInteractableException)
                {
                    if (attempt == maxAttempts - 1)
                    {
                        throw;
                    }

                    Driver.ScrollElementIntoView(playButton);
                    await Sleep(5000, cancellationToken);
                    continue;
                }
            }

            await Task.Delay(UiSettleDelay, cancellationToken);
            video = Driver.TryFindElement(By.XPath("//video[@src]"));
            if (video is not null)
            {
                break;
            }

            if (attempt == maxAttempts - 1)
            {
                Logger.Warning("Video element not found, video probably unavailable");
                return "";
            }

            await Task.Delay(Config.GetRetryDelay(), cancellationToken);
        }

        var url = video!.GetAttribute("src")!;
        Driver.SwitchTo().DefaultContent();
        return url;
    }

    private static string CompactSpaces(string input)
    {
        input = input.Trim();
        return MultiSpaceRegex().Replace(input, " ");
    }

    public static void ClearCache()
    {
        FileUtility.SilentlyRemoveFile(CachePath);
    }

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex MultiSpaceRegex();
}