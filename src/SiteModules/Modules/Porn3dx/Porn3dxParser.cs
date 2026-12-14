

using NicheImageRipper.Sdk.Common.ExtensionMethods;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.Exceptions;
using NicheImageRipper.Sdk.SiteParsing;
using OpenQA.Selenium;
using WebDriver = NicheImageRipper.Sdk.Driver.WebDriver;

namespace NicheImageRipper.SiteModules.Modules.Porn3dx;

public class Porn3dxParser : HtmlParser, IHtmlParser, IUpdatableHtmlParser
{
    public static string ParserName => "porn3dx";
    public static string[] SupportedUrls => ["https://porn3dx.com/"];

    private const string ItemKeyPrefix = "post:";

    // Posts are only added, so only visiting posts not ripped before is the default. A full diff revisits every post
    // to also catch deleted ones
    public static GalleryUpdateStrategy DefaultUpdateStrategy => GalleryUpdateStrategy.NewItemsOnly;

    public static GalleryUpdateStrategy[] SupportedUpdateStrategies =>
        [GalleryUpdateStrategy.NewItemsOnly, GalleryUpdateStrategy.FullDiff];

    // The profile lists the newest posts first
    public NewItemPlacement NewItemPlacement => NewItemPlacement.Start;
    public GalleryUpdateContext? UpdateContext { get; set; }

    /// <summary>Item keys of the links the last parse returned, by URL.</summary>
    private readonly Dictionary<string, string> _itemKeys = [];

    /// <summary>
    ///     Files are keyed by their post's path and position (<c>post:{path}/{index}</c>), so an update rip can skip
    ///     visiting posts it already ripped, and videos (whose CDN URLs can change between rips) stay the same item.
    /// </summary>
    public string GetItemKey(FileLink link) => _itemKeys.GetValueOrDefault(link.Url, link.Url);

    public Porn3dxParser(WebDriver driver,  Dictionary<string, string> requestHeaders,
                         FilenameScheme filenameScheme = FilenameScheme.Original) : base(driver, 
        requestHeaders, IHtmlParser.GetFilenameScheme<Porn3dxParser>(filenameScheme))
    {
    }

    /// <summary>
    ///     Parses the HTML for porn3dx.com and extracts the relevant information necessary for downloading images from the site
    /// </summary>
    /// <returns>A RipInfo object containing the image links and the directory name</returns>
    public override async Task<RipInfo> Parse(CancellationToken cancellationToken = default)
    {
        var maxRetries = Config.GetMaxAttempts();
        const string cookieName = "porn3dx_session";

        var cookies = Config.GetSiteConfig(ParserName)?.Cookies ?? [];
        if (cookies.Length == 0)
        {
            throw new MissingCookieException(cookieName, ParserName);
        }

        var cookie = cookies[0];
        var cookieJar = Driver.Manage().Cookies;
        cookieJar.DeleteCookieNamed(cookieName);
        cookieJar.AddCookie(new Cookie(cookieName, cookie));
        var lazyLoadArgs = new LazyLoadArgs
        {
            ScrollBy = true,
            Increment = LazyLoadArgs.FineIncrement,
            ScrollPauseTime = 1000
        };

        var soup = await Soupify(lazyLoadArgs: lazyLoadArgs, cancellationToken: cancellationToken);
        var dirName = soup
                     .SelectSingleNodeOrThrow(
                          "//div[@class='items-center self-center text-sm font-bold leading-none text-white ']")
                     .InnerText;
        var origUrl = CurrentUrl;
        var posts = new List<string>();
        var id = 0;
        var waitedElement =
            await WaitForElement("//a[@id='gallery-0']", timeout: 50, cancellationToken: cancellationToken);
        if (waitedElement is not null)
        {
            throw new RipperException("Element could not be found");
        }

        while (true)
        {
            var post = Driver.TryFindElement(By.Id($"gallery-{id}"));
            if (post is null)
            {
                break;
            }

            posts.Add(post.GetHref());
            id++;
        }

        _itemKeys.Clear();
        var knownPosts = GetPostsToSkip();
        var images = new List<StringFileLinkWrapper>();
        foreach (var (i, post)in posts.Enumerate())
        {
            var postPath = new Uri(new Uri(origUrl), post).AbsolutePath.Trim('/');
            if (knownPosts.Contains(postPath))
            {
                Logger.Debug("Skipping post ripped before: {Post}", post);
                continue;
            }

            var contentFound = false;
            var postStart = images.Count;
            Logger.Information("Parsing post {i} of {totalPosts}", i + 1, posts.Count);
            while (!contentFound)
            {
                CurrentUrl = post;
                await Sleep(100, cancellationToken: cancellationToken);
                var iframes = Driver.FindElements(By.XPath("//main[@id='postView']//iframe"));
                var pictures = Driver.FindElements(By.XPath("//picture"));
                while (iframes?.Count == 0 && pictures?.Count == 0)
                {
                    await Sleep(5000, cancellationToken: cancellationToken);
                    if (CurrentUrl == origUrl)
                    {
                        var ad = Driver.TryFindElement(
                            By.XPath("//div[@class='ex-over-top ex-opened']//div[@class='ex-over-btn']"));
                        ad?.Click();
                    }

                    CleanTabs("porn3dx");
                    iframes = Driver.FindElements(By.XPath("//main[@id='postView']//iframe"));
                    pictures = Driver.FindElements(By.XPath("//picture"));
                }

                if (iframes?.Count != 0)
                {
                    foreach (var iframe in iframes!)
                    {
                        var iframeUrl = iframe.GetSrc();
                        if (!iframeUrl.Contains("iframe.mediadelivery.net"))
                        {
                            continue;
                        }

                        contentFound = true;
                        Driver.SwitchTo().Frame(iframe);
                        string url = null!;
                        var maxQuality = 0;
                        for (var _ = 0; _ < maxRetries; _++)
                        {
                            var source = Driver.TryFindElement(By.XPath("//video/source")) ??
                                         Driver.FindElement(By.XPath("//video"));
                            url = source.GetSrc();
                            if (url.StartsWith("blob:") || url == "")
                            {
                                await Sleep(500, cancellationToken: cancellationToken);
                                continue;
                            }

                            var qualities = Driver.FindElements(By.XPath("//button[@data-plyr='quality']"));
                            maxQuality = qualities.Select(quality => int.Parse(quality.GetDomAttribute("value")!))
                                                  .Prepend(0).Max();
                            break;
                        }

                        images.Add($"{url}{{{maxQuality}}}{iframeUrl}");
                        Driver.SwitchTo().DefaultContent();
                    }
                }

                if (pictures?.Count != 0)
                {
                    foreach (var picture in pictures!)
                    {
                        contentFound = true;
                        var imgs = picture.FindElements(By.XPath(".//img"));
                        images.AddRange(imgs.Select(img => img.GetSrc())
                                            .Where(url =>
                                                 url.Contains("m.porn3dx.com") && !url.Contains("avatar") &&
                                                 !url.Contains("thumb")).Select(url => (StringFileLinkWrapper)url));
                    }
                }
            }

            RecordItemKeys(postPath, images.Skip(postStart));
        }

        return await RipInfo.FromUrlListAsync(images, dirName, FilenameScheme);
    }

    /// <summary>
    ///     Posts to skip visiting on this rip: those with files among the items already ripped, on a
    ///     <see cref="GalleryUpdateStrategy.NewItemsOnly"/> update. Empty otherwise, as a full diff needs every post.
    /// </summary>
    private HashSet<string> GetPostsToSkip()
    {
        var posts = new HashSet<string>();
        if (UpdateContext is not { Strategy: GalleryUpdateStrategy.NewItemsOnly } context)
        {
            return posts;
        }

        foreach (var key in context.KnownItemKeys)
        {
            var indexSeparator = key.LastIndexOf('/');
            if (key.StartsWith(ItemKeyPrefix, StringComparison.Ordinal) && indexSeparator > ItemKeyPrefix.Length)
            {
                posts.Add(key[ItemKeyPrefix.Length..indexSeparator]);
            }
        }

        return posts;
    }

    /// <summary>Records the item keys of a post's files, in the order they're added to the rip.</summary>
    private void RecordItemKeys(string postPath, IEnumerable<StringFileLinkWrapper> links)
    {
        foreach (var (i, link) in links.Enumerate())
        {
            // Keyed by FileLink.Url, which RipInfo normalizes from the raw URL (videos resolve to their playlist URL).
            // A URL seen before keeps its first key, as RipInfo only keeps the first of repeated URLs
            _itemKeys.TryAdd(FileLink.WithDownloadResolvedFilename(link.ToString(), FilenameScheme).Url,
                $"{ItemKeyPrefix}{postPath}/{i}");
        }
    }
}