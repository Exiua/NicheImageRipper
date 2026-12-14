using System.Text.RegularExpressions;
using HtmlAgilityPack;
using NicheImageRipper.Sdk.Common.ExtensionMethods;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.Exceptions;
using NicheImageRipper.Sdk.SiteParsing;
using OpenQA.Selenium;
using WebDriver = NicheImageRipper.Sdk.Driver.WebDriver;

namespace NicheImageRipper.SiteModules.Modules.Newgrounds;

// Art and audio live on per-user subdomains, e.g. someone.newgrounds.com
public partial class NewgroundsParser : HtmlParser, IHtmlParser, IWildcardSubdomainHtmlParser, IUpdatableHtmlParser
{
    public static string ParserName => "newgrounds";
    public static string[] SupportedUrls { get; } = ["https://newgrounds.com/"];

    private const string ItemKeyPrefix = "post:";
    private static readonly Uri UrlBase = new("https://localhost/");

    // Posts are only added, so only visiting posts not ripped before is the default. A full diff revisits every post
    // to also catch deleted ones and art galleries that had images added
    public static GalleryUpdateStrategy DefaultUpdateStrategy => GalleryUpdateStrategy.NewItemsOnly;

    public static GalleryUpdateStrategy[] SupportedUpdateStrategies =>
        [GalleryUpdateStrategy.NewItemsOnly, GalleryUpdateStrategy.FullDiff];

    // The art and movie listings show the newest posts first
    public NewItemPlacement NewItemPlacement => NewItemPlacement.Start;
    public GalleryUpdateContext? UpdateContext { get; set; }

    /// <summary>Item keys of the links the last parse returned, by URL.</summary>
    private readonly Dictionary<string, string> _itemKeys = [];

    /// <summary>
    ///     Files are keyed by their post's path and position (<c>post:{path}/{index}</c>), so an update rip can skip
    ///     visiting posts it already ripped, and files stay the same item when their URL's cache-busting query changes.
    /// </summary>
    public string GetItemKey(FileLink link) => _itemKeys.GetValueOrDefault(link.Url, link.Url);

    public NewgroundsParser(WebDriver driver,  Dictionary<string, string> requestHeaders,
                            FilenameScheme filenameScheme = FilenameScheme.Original) : base(driver, 
        requestHeaders, IHtmlParser.GetFilenameScheme<NewgroundsParser>(filenameScheme))
    {
    }

    /// <summary>
    ///     Parses the HTML for rule34.xxx and extracts the relevant information necessary for downloading images from the site
    /// </summary>
    /// <returns>A RipInfo object containing the image links and the directory name</returns>
    public override async Task<RipInfo> Parse(CancellationToken cancellationToken = default)
    {
        const string cookieName = "vmk1du5I8m";
        var lazyLoadArgs = new LazyLoadArgs
        {
            ScrollBy = true
        };
        var cookies = Config.GetSiteConfig(ParserName)?.Cookies ?? [];
        if (cookies.Length == 0)
        {
            throw new MissingCookieException(cookieName, ParserName);
        }
        
        var cookie = cookies[0];
        var cookieJar = Driver.Manage().Cookies;
        cookieJar.DeleteAllCookies();
        cookieJar.AddCookie(new Cookie(cookieName, cookie));
        var baseUri = CurrentUrl.Split("/")[..3];
        var baseUriString = string.Join("/", baseUri);
        var soup = await Soupify(baseUriString, cancellationToken: cancellationToken);
        var dirName = soup.SelectSingleNodeOrThrow("//a[@class='user-link']").InnerText.Trim();
        var headerButtons = soup.SelectSingleNodeOrThrow("//div[@class='user-header-buttons']")
                                .SelectNodesOrThrow(".//a");
        var hasMovies = false;
        var hasArt = false;
        foreach (var button in headerButtons)
        {
            var href = button.GetHref();
            switch (href)
            {
                case "/movies":
                    hasMovies = true;
                    break;
                case "/art":
                    hasArt = true;
                    break;
            }
        }

        _itemKeys.Clear();
        var knownPosts = GetPostsToSkip();
        var images = new List<StringFileLinkWrapper>();
        if (hasArt)
        {
            soup = await Soupify($"{baseUriString}/art", lazyLoadArgs: lazyLoadArgs, cancellationToken: cancellationToken);
            var posts = GetPosts(soup, false);
            var numPosts = posts.Count;
            foreach (var (i, post) in posts.Enumerate())
            {
                var postPath = GetPostPath(post);
                if (knownPosts.Contains(postPath))
                {
                    Logger.Debug("Skipping art post ripped before: {Post}", post);
                    continue;
                }

                Logger.Information("Parsing Art Post {i}/{numPosts}", i + 1, numPosts);
                var postStart = images.Count;
                soup = await Soupify(post, lazyLoadArgs: lazyLoadArgs, delay: 100, cancellationToken: cancellationToken);
                var artImages = soup.SelectSingleNode("//div[contains(@class, 'art-images')]");
                if (artImages is not null)
                {
                    var links = artImages.SelectNodesOrThrow(".//img")
                                         .Select(img => (StringFileLinkWrapper)img.GetSrc());
                    images.AddRange(links);
                }
                else
                {
                    var artViewGallery = soup.SelectSingleNode("//div[@class='art-view-gallery']");
                    if (artViewGallery is not null)
                    {
                        var seen = new HashSet<string>();
                        while (true)
                        {
                            artViewGallery = soup.SelectSingleNodeOrThrow("//div[@class='art-view-gallery']");
                            var container =
                                artViewGallery.SelectSingleNodeOrThrow(
                                    ".//div[@class='ng-img-container-sync relative']");
                            var anchor = container.SelectSingleNodeOrThrow(".//a");
                            var link = anchor.GetHref();
                            if (!seen.Add(link))
                            {
                                break;
                            }

                            images.Add(link);
                            var nextBtn = Driver.FindElement(By.XPath("//a[@class='gallery-nav right']"));
                            try
                            {
                                nextBtn.Click();
                            }
                            catch (ElementClickInterceptedException)
                            {
                                var blackoutZone =
                                    Driver.FindElement(By.XPath("(//div[@class='blackout-bookend'])[3]"));
                                blackoutZone.Click();
                                nextBtn.Click();
                            }

                            await Sleep(500, cancellationToken);
                            soup = await Soupify(cancellationToken: cancellationToken);
                        }
                    }
                    else
                    {
                        var img = soup.SelectSingleNodeOrThrow("//div[@class='image']")
                                      .SelectSingleNodeOrThrow(".//img");
                        images.Add(img.GetSrc());
                    }
                }

                RecordItemKeys(postPath, images.Skip(postStart));
            }
        }

        if (hasMovies)
        {
            soup = await Soupify($"{baseUriString}/movies", lazyLoadArgs: lazyLoadArgs, cancellationToken: cancellationToken);
            var posts = GetPosts(soup, true);
            var numPosts = posts.Count;
            foreach (var (i, post) in posts.Enumerate())
            {
                var postPath = GetPostPath(post);
                if (knownPosts.Contains(postPath))
                {
                    Logger.Debug("Skipping movie post ripped before: {Post}", post);
                    continue;
                }

                await Sleep(100, cancellationToken);
                Logger.Information("Parsing Movie Post {i}/{numPosts}", i + 1, numPosts);
                var postStart = images.Count;
                CurrentUrl = post;
                await LazyLoad(lazyLoadArgs, cancellationToken);
                var videoStart = Driver.TryFindElement(By.XPath("//div[@class='video-barrier']/child::*[2]"));
                if (videoStart is not null)
                {
                    try
                    {
                        videoStart.Click();
                    }
                    catch (ElementClickInterceptedException)
                    {
                        var blackoutZone = Driver.FindElement(By.XPath("(//div[@class='blackout-bookend'])[3]"));
                        blackoutZone.Click();
                        videoStart.Click();
                    }

                    await Sleep(500, cancellationToken);
                    var optionsBtn = Driver.FindElement(By.XPath("//button[@title='Display Options']"));
                    optionsBtn.Click();
                    var highestRes =
                        Driver.TryFindElement(By.XPath("//div[@class='ng-option-select']/child::*[2]/child::*[1]"));
                    if (highestRes is not null)
                    {
                        var classes = highestRes.GetDomAttribute("class")!;
                        if (!classes.Contains("selected"))
                        {
                            highestRes.Click();
                        }
                    }

                    soup = await Soupify(cancellationToken: cancellationToken);
                    var video = soup.SelectSingleNodeOrThrow("//video");
                    var videoUrl = video.SelectSingleNodeOrThrow(".//source").GetSrc();
                    while (videoUrl.StartsWith("data:"))
                    {
                        await Sleep(1000, cancellationToken);
                        soup = await Soupify(cancellationToken: cancellationToken);
                        video = soup.SelectSingleNodeOrThrow("//video");
                        videoUrl = video.SelectSingleNodeOrThrow(".//source").GetSrc();
                    }

                    images.Add(videoUrl);
                }
                else
                {
                    soup = await Soupify(cancellationToken: cancellationToken);
                    // Assumes the video is an emulated flash video
                    var script = soup.SelectSingleNodeOrThrow("//div[@class='body-guts top']")
                                     .SelectNodesOrThrow(".//script")[1]
                                     .InnerText;
                    var videoUrl = NewgroundsRegex().Match(script).Value;
                    images.Add(videoUrl);
                }

                RecordItemKeys(postPath, images.Skip(postStart));
            }
        }

        return await RipInfo.FromUrlListAsync(images, dirName, FilenameScheme);

        // ReSharper disable once VariableHidesOuterVariable
        List<string> GetPosts(HtmlNode soup, bool movies)
        {
            var posts = new List<string>();
            var postYears = soup.SelectSingleNodeOrThrow("//div[@class='userpage-browse-content']//div")
                                .SelectNodesOrThrow("./div");
            foreach (var postYear in postYears)
            {
                var postLinks = postYear.SelectNodesOrThrow(!movies
                    ? ".//div[@class='span-1 align-center']"
                    : ".//div[@class='portalsubmission-cell']");

                var postLinksList = postLinks.Select(post => post.SelectSingleNodeOrThrow(".//a").GetHref());
                posts.AddRange(postLinksList);
            }

            return posts;
        }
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
            // Keyed by FileLink.Url, which RipInfo normalizes from the raw URL. A URL seen before keeps its first key,
            // as RipInfo only keeps the first of repeated URLs
            _itemKeys.TryAdd(FileLink.WithDownloadResolvedFilename(link.ToString(), FilenameScheme).Url,
                $"{ItemKeyPrefix}{postPath}/{i}");
        }
    }

    /// <summary>A post from its URL (absolute or relative): the path, so it survives a change of subdomain.</summary>
    private static string GetPostPath(string postUrl) => new Uri(UrlBase, postUrl).AbsolutePath.Trim('/');

    [GeneratedRegex(@"swf: ?""([^""]+)""")]
    private static partial Regex NewgroundsRegex();
}