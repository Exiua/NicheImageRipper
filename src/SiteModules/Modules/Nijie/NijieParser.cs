using System.Text.RegularExpressions;
using NicheImageRipper.Sdk.Common.ExtensionMethods;
using NicheImageRipper.Sdk.Configuration;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.Exceptions;
using NicheImageRipper.Sdk.SiteParsing;
using OpenQA.Selenium;
using WebDriver = NicheImageRipper.Sdk.Driver.WebDriver;

namespace NicheImageRipper.SiteModules.Modules.Nijie;
public partial class NijieParser : HtmlParser, IHtmlParser, IUpdatableHtmlParser
{
    public static string ParserName => "nijie";
    public static string[] SupportedUrls => ["https://nijie.info/"];

    // Posts are only added, so by default posts ripped before aren't loaded again. A full diff loads every post to
    // also catch images added to an existing post
    public static GalleryUpdateStrategy DefaultUpdateStrategy => GalleryUpdateStrategy.NewItemsOnly;

    public static GalleryUpdateStrategy[] SupportedUpdateStrategies =>
        [GalleryUpdateStrategy.NewItemsOnly, GalleryUpdateStrategy.FullDiff];

    // Illusts and doujins are each listed newest first
    public NewItemPlacement NewItemPlacement => NewItemPlacement.Start;
    public GalleryUpdateContext? UpdateContext { get; set; }

    /// <summary>Item keys of the links the last parse returned, by URL.</summary>
    private readonly Dictionary<string, string> _itemKeys = [];

    /// <summary>Images are keyed by post id and position (<c>post:{id}/{index}</c>), as the image host can change.</summary>
    public string GetItemKey(FileLink link) => _itemKeys.GetValueOrDefault(link.Url, link.Url);

    private static string GetItemKey(string postId, int index) => $"post:{postId}/{index}";

    /// <summary>Whether a post's images were ripped before, on a NewItemsOnly update, so it needn't be loaded.</summary>
    private bool IsKnownPost(string postId) =>
        UpdateContext is { Strategy: GalleryUpdateStrategy.NewItemsOnly } context &&
        context.IsKnown(GetItemKey(postId, 0));

    /// <summary>The post id from a post link (<c>view.php?id={id}</c>).</summary>
    private static string GetPostId(string post) =>
        NijieRegex().Match(post) is { Success: true } match ? match.Groups[1].Value : post.Split("?")[^1];

    /// <summary>A post's image links, recording their item keys.</summary>
    private List<StringFileLinkWrapper> ToPostLinks(string postId, IEnumerable<string> urls)
    {
        var links = new List<StringFileLinkWrapper>();
        foreach (var (i, url) in urls.Enumerate())
        {
            var link = FileLink.Create(url, FilenameScheme);
            _itemKeys.TryAdd(link.Url, GetItemKey(postId, i));
            links.Add(link);
        }

        return links;
    }

    private const int Delay = 500;
    private static int Retries => Config.GetMaxAttempts();
    protected override bool RequiresLogin => true;

    public NijieParser(WebDriver driver,  Dictionary<string, string> requestHeaders, FilenameScheme filenameScheme = FilenameScheme.Original) : base(driver,  requestHeaders, IHtmlParser.GetFilenameScheme<NijieParser>(filenameScheme))
    {
    }

    /// <summary>
    ///     Parses the HTML for nijie.info and extracts the relevant information necessary for downloading images from the site
    /// </summary>
    /// <returns>A RipInfo object containing the image links and the directory name</returns>
    public override async Task<RipInfo> Parse(CancellationToken cancellationToken = default)
    {
        _itemKeys.Clear();
        var memberId = NijieRegex().Match(CurrentUrl).Groups[1].Value;
        var soup = await Soupify($"https://nijie.info/members_illust.php?id={memberId}", delay: Delay, cancellationToken: cancellationToken);
        var dirName = soup.SelectSingleNodeOrThrow("//a[@class='name']").InnerText;
        var posts = new List<string>();
        var count = 1;
        while (true)
        {
            Logger.Information("Parsing illustration posts page {count}", count);
            count++;
            var postTags = soup.SelectSingleNodeOrThrow("//div[@class='mem-index clearboth']").SelectNodesOrThrow(".//p[@class='nijiedao']");
            var postLinks = postTags.Select(link => link.SelectSingleNodeOrThrow(".//a").GetHref()).ToList();
            posts.AddRange(postLinks);
            // Posts are newest first, so once a whole page was ripped before, the rest were too. A page with some new
            // posts doesn't stop, in case posts were published out of order
            if (postLinks.Count > 0 && postLinks.All(post => IsKnownPost(GetPostId(post))))
            {
                Logger.Information("Reached posts ripped before; stopping");
                break;
            }

            var nextPageBtn = soup.SelectSingleNode("//div[@class='right']");
            if (nextPageBtn is null)
            {
                break;
            }

            nextPageBtn = nextPageBtn.SelectSingleNode(".//p[@class='page_button']");
            if (nextPageBtn is not null)
            {
                var nextPage = nextPageBtn.SelectSingleNodeOrThrow(".//a").GetHref().Replace("&amp;", "&");
                soup = await Soupify($"https://nijie.info{nextPage}", delay: Delay, cancellationToken: cancellationToken);
            }
            else
            {
                break;
            }
        }

        Logger.Information("Parsing illustration posts...");
        var images = new List<StringFileLinkWrapper>();
        foreach (var(i, post)in posts.Enumerate())
        {
            Logger.Information("Parsing illustration post {i}/{posts.Count}", i + 1, posts.Count);
            var postId = post.Split("?")[^1];
            if (IsKnownPost(GetPostId(post)))
            {
                continue;
            }

            soup = await Soupify($"https://nijie.info/view_popup.php?{postId}", delay: Delay, cancellationToken: cancellationToken);
            IEnumerable<string> imgs = null!;
            for (var retryCount = 0; retryCount < Retries; retryCount++)
            {
                try
                {
                    var imageWindow = soup.SelectSingleNodeOrThrow("//div[@id='img_window']");
                    var imageNode = imageWindow.SelectNodes(".//a/img");
                    imgs = imageNode is not null ? imageNode.Select(img => Protocol + img.GetSrc()) : [Protocol + imageWindow.SelectSingleNodeOrThrow(".//video").GetSrc()];
                    break;
                }
                catch (NullReferenceException)
                {
                    await Task.Delay(Delay * 10, cancellationToken);
                    soup = await Soupify($"https://nijie.info/view_popup.php?{postId}", delay: Delay, cancellationToken: cancellationToken);
                    if (retryCount == Retries - 1)
                    {
                        throw new RipperException("Failed to parse illustration post");
                    }
                }
            }

            images.AddRange(ToPostLinks(GetPostId(post), imgs));
        }

        soup = await Soupify($"https://nijie.info/members_dojin.php?id={memberId}", delay: Delay, cancellationToken: cancellationToken);
        posts = [];
        var doujins = soup.SelectSingleNodeOrThrow("//div[@class='mem-index clearboth']").SelectNodes("./div");
        if (doujins is null)
        {
            return await RipInfo.FromUrlListAsync(images, dirName, FilenameScheme);
        }

        posts.AddRange(doujins.Select(doujin => doujin.SelectSingleNodeOrThrow(".//a").GetHref()));
        foreach (var(i, post)in posts.Enumerate())
        {
            Logger.Information("Parsing doujin post {i}/{posts.Count}", i + 1, posts.Count);
            var postId = post.Split("?")[^1];
            if (IsKnownPost(GetPostId(post)))
            {
                continue;
            }

            soup = await Soupify($"https://nijie.info/view_popup.php?{postId}", delay: Delay, cancellationToken: cancellationToken);
            IEnumerable<string> imgs = null!;
            for (var retryCount = 0; retryCount < Retries; retryCount++)
            {
                try
                {
                    imgs = soup.SelectSingleNodeOrThrow("//div[@id='img_window']").SelectNodesOrThrow(".//a/img").Select(img => Protocol + img.GetSrc());
                    break;
                }
                catch (NullReferenceException)
                {
                    await Task.Delay(Delay * 10, cancellationToken);
                    soup = await Soupify($"https://nijie.info/view_popup.php?{postId}", delay: Delay, cancellationToken: cancellationToken);
                    if (retryCount == Retries - 1)
                    {
                        throw new RipperException("Failed to parse doujin post");
                    }
                }
            }

            images.AddRange(ToPostLinks(GetPostId(post), imgs));
        }

        return await RipInfo.FromUrlListAsync(images, dirName, FilenameScheme);
    }

    protected override async Task<bool> SiteLoginHelper(CancellationToken cancellationToken = default)
    {
        var origUrl = CurrentUrl;
        var credentials = Config.GetSiteConfig(ParserName)?.Login;
        var(username, password) = credentials.Deconstruct();
        if (username.IsNullOrEmpty() || password.IsNullOrEmpty())
        {
            Logger.Warning("No login credentials found for {ParserName}. Please set them in the config file.", ParserName);
            return false;
        }
        
        CurrentUrl = "https://nijie.info/login.php";
        if (CurrentUrl.Contains("age_ver.php"))
        {
            Driver.FindElement(By.XPath("//li[@class='ok']")).Click();
            while (!CurrentUrl.Contains("login.php"))
            {
                await Sleep(100, cancellationToken);
            }
        }

        Driver.FindElement(By.XPath("//input[@name='email']")).SendKeys(username);
        Driver.FindElement(By.XPath("//input[@name='password']")).SendKeys(password);
        Driver.FindElement(By.XPath("//input[@class='login_button']")).Click();
        while (CurrentUrl.Contains("login.php"))
        {
            await Sleep(100, cancellationToken);
        }

        CurrentUrl = origUrl;
        return true;
    }

    [GeneratedRegex(@"id=(\d+)")]
    private static partial Regex NijieRegex();
}