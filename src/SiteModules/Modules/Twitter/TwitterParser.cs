using System.Text.RegularExpressions;
using NicheImageRipper.Sdk.Common.ExtensionMethods;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.Exceptions;
using NicheImageRipper.Sdk.FileDownloading;
using NicheImageRipper.Sdk.SiteParsing;
using WebDriver = NicheImageRipper.Sdk.Driver.WebDriver;

namespace NicheImageRipper.SiteModules.Modules.Twitter;

public partial class TwitterParser : HtmlParser, IHtmlParser, IMultiSiteHtmlParser, IUpdatableHtmlParser
{
    public static string ParserName => "twitter";
    public static string[] SupportedUrls => ["https://x.com/"];
    public static string[] AdditionalParserNames { get; } = ["x"];

    private const string ItemKeyPrefix = "post:";

    // Tweets are only added, so only visiting tweets not ripped before is the default. A full diff revisits every
    // tweet to also catch deleted ones
    public static GalleryUpdateStrategy DefaultUpdateStrategy => GalleryUpdateStrategy.NewItemsOnly;

    public static GalleryUpdateStrategy[] SupportedUpdateStrategies =>
        [GalleryUpdateStrategy.NewItemsOnly, GalleryUpdateStrategy.FullDiff];

    // The media tab lists the newest tweets first
    public NewItemPlacement NewItemPlacement => NewItemPlacement.Start;
    public GalleryUpdateContext? UpdateContext { get; set; }

    /// <summary>Item keys of the links the last parse returned, by URL.</summary>
    private readonly Dictionary<string, string> _itemKeys = [];

    /// <summary>Number of media links recorded per tweet, so a retried tweet's links continue its indices.</summary>
    private readonly Dictionary<string, int> _tweetMediaCounts = [];

    /// <summary>
    ///     Media is keyed by its tweet and position (<c>post:{statusId}/{index}</c>), so an update rip can skip
    ///     visiting tweets it already ripped, and captured video playlists stay the same item if their URL changes.
    /// </summary>
    public string GetItemKey(FileLink link) => _itemKeys.GetValueOrDefault(link.Url, link.Url);

    public TwitterParser(WebDriver driver,  Dictionary<string, string> requestHeaders,
                         FilenameScheme filenameScheme = FilenameScheme.Original) : base(driver, 
        requestHeaders, IHtmlParser.GetFilenameScheme<TwitterParser>(filenameScheme))
    {
    }

    /// <summary>
    ///     Parses the HTML for twitter.com/x.com and extracts the relevant information necessary for downloading images from the site
    /// </summary>
    /// <returns>A RipInfo object containing the image links and the directory name</returns>
    public override async Task<RipInfo> Parse(CancellationToken cancellationToken = default)
    {
        #region Method-Global Variables

        const int trueBaseWaitTime = 2500;
        const int baseWaitTime = trueBaseWaitTime;
        const int maxWaitTime = 60000;
        var waitTime = baseWaitTime;
        var maxRetries = Config.GetMaxAttempts();
        var streak = 0;

        #endregion

        const string cookieName = "auth_token";
        var cookies = Config.GetSiteConfig(ParserName)?.Cookies ?? [];
        if (cookies.Length == 0)
        {
            throw new MissingCookieException(cookieName, ParserName);
        }
        
        _itemKeys.Clear();
        _tweetMediaCounts.Clear();
        var knownTweets = GetTweetsToSkip();
        var cookieValue = cookies[0];
        var cookieJar = Driver.GetCookieJar();
        cookieJar.AddCookie(cookieName, cookieValue);
        var dirName = CurrentUrl.Split("/")[3];
        if (!CurrentUrl.Contains("/media"))
        {
            CurrentUrl = $"https://twitter.com/{dirName}/media";
        }

        await Task.Delay(waitTime, cancellationToken);
        var postLinks = new OrderedHashSet<string>();
        var newPosts = true;
        while (newPosts)
        {
            newPosts = false;
            var newUnknownPosts = false;
            var soup = await Soupify(cancellationToken: cancellationToken);
            var rows = soup.SelectSingleNodeOrThrow("//section").SelectSingleNodeOrThrow(".//div")
                           .SelectNodesOrThrow("./div");
            foreach (var row in rows)
            {
                var posts = row.SelectNodesOrThrow(".//li");
                foreach (var post in posts)
                {
                    var postLinkNode = post.SelectSingleNode(".//a");
                    if (postLinkNode is null)
                    {
                        continue;
                    }

                    var postLink = postLinkNode.GetHref();
                    if (postLinks.Add(postLink))
                    {
                        newPosts = true;
                        if (GetStatusId(postLink) is not { } statusId || !knownTweets.Contains(statusId))
                        {
                            newUnknownPosts = true;
                        }
                    }
                }
            }

            // Tweets are listed newest first, so once a whole scroll's worth of new tweets was all ripped before,
            // the rest are older and were too
            if (newPosts && !newUnknownPosts && knownTweets.Count > 0)
            {
                Logger.Information("Reached tweets ripped before; not scrolling further");
                break;
            }

            if (newPosts)
            {
                ScrollPage();
                await Task.Delay(waitTime, cancellationToken);
            }
        }

        var (capturer, b) = await ConfigureNetworkCapture<TwitterVideoCapturer>(cancellationToken);
        await using var bidi = b;
        // var capturer = new TwitterVideoCapturer();
        // var bidi = await Driver.AsBiDiAsync();
        // await bidi.Network.OnResponseCompletedAsync(capturer.CaptureHook);
        var images = new List<StringFileLinkWrapper>();
        var failedUrls = new List<(int, string)>();
        foreach (var (i, link)in postLinks.Enumerate())
        {
            var postLink = $"https://twitter.com{link}";
            if (GetStatusId(link) is { } knownId && knownTweets.Contains(knownId))
            {
                Logger.Debug("Skipping tweet ripped before: {postLink}", postLink);
                continue;
            }

            Logger.Information("Post {index}/{totalLinks}: {postLink}", i + 1, postLinks.Count, postLink);
            var (links, retryUrls) = await TwitterParserHelper(postLink, false);
            var videoLinks = capturer.GetNewVideoLinks();
            RecordItemKeys(postLink, videoLinks.Concat(links));
            images.AddRange(videoLinks.ToStringFileLinks());
            var totalFound = images.Count;
            images.AddRange(links.ToStringFileLinks());
            foreach (var (j, url)in retryUrls)
            {
                failedUrls.Add((totalFound + j, url));
            }
        }

        if (failedUrls.Count > 0)
        {
            cookieJar.DeleteAllCookies();
            cookieJar.AddCookie("auth_token", cookieValue);
            capturer.Flush();
            await Task.Delay(600_000, cancellationToken); // Wait 10 minutes before retrying failed links
            var failed = failedUrls.Select(url => url).ToList();
            failedUrls = [];
            var offset = 0;
            foreach (var (i, (index, link))in failed.Enumerate())
            {
                Logger.Information("Retrying failed post {index}/{totalLinks}: {postLink}", i + 1, failed.Count, link);
                var (links, retryUrls) = await TwitterParserHelper(link, true);
                RecordItemKeys(link, links);
                var linkTemp = links.Select(x => (StringFileLinkWrapper)x);
                failedUrls.AddRange(retryUrls);
                images.InsertRange(index + offset, linkTemp);
                offset += links.Count;
            }
        }

        return await RipInfo.FromUrlListAsync(images, dirName, FilenameScheme);

        async Task<(List<string>, List<(int, string)>)> TwitterParserHelper(string postLink, bool logFailure)
        {
            var postImages = new List<string>();
            // ReSharper disable once VariableHidesOuterVariable
            var failedUrls = new List<(int, string)>();
            var found = 0;
            for (var i = 0; i < maxRetries; i++)
            {
                var mediaFound = false;
                try
                {
                    var soup = await Soupify(postLink, delay: baseWaitTime, xpath: "//article",
                        cancellationToken: cancellationToken);
                    var articles = soup.SelectNodesOrThrow("//article");
                    foreach (var article in articles)
                    {
                        var content = article.SelectSingleNodeOrThrow("./div").SelectSingleNodeOrThrow("./div");
                        var temp = content.SelectNodesOrThrow("./div");
                        content = temp.Count > 2 ? temp[2] : temp[1];
                        temp = content.SelectNodesOrThrow("./div");
                        if (temp.Count <= 1)
                        {
                            continue; // Most likely comment section
                        }

                        content = content.SelectNodesOrThrow("./div")[1];
                        var imgs = content.SelectNodesSafe(".//img");
                        foreach (var img in imgs)
                        {
                            var link = img.GetSrc().Replace("&amp;", "&");
                            if (link.Contains("/emoji/"))
                            {
                                continue;
                            }

                            if (link.Contains("&name="))
                            {
                                link = link.Split("&name=")[0];
                                link = $"{link}&name=4096x4096"; // Get the highest resolution image
                            }

                            postImages.Add(link);
                            found += 1;
                            mediaFound = true;
                        }

                        var gifs = content.SelectNodesSafe(".//video");
                        foreach (var gif in gifs)
                        {
                            postImages.Add(gif.GetSrc());
                            found += 1;
                            mediaFound = true;
                        }
                    }

                    break;
                }
                catch
                {
                    streak = 0;
                    var waitBoost = 0;
                    if (i == maxRetries - 1)
                    {
                        Logger.Warning("Failed to get media: {PostLink}", postLink);
                        if (logFailure)
                        {
                            FailedUrlLog.Record(FailedUrlEntry.Create(FailureStage.Parse, FailureKind.Other,
                                nameof(TwitterParser), postLink, GivenUrl, "Failed to get media from post"));
                        }

                        failedUrls.Add((found, postLink));
                        continue;
                    }

                    if (i == maxRetries - 2)
                    {
                        //baseWaitTime = waitTime
                        waitBoost = 300_000; // Wait 5 minutes before retrying
                        // Arbitrary, but should be enough time to get around rate limiting
                    }

                    waitTime = Math.Min(baseWaitTime * (int)Math.Pow(2, i), maxWaitTime);
                    var jitter = (int)(Random.Shared.NextDouble() * waitTime);
                    waitTime += jitter + waitBoost;
                    Logger.Warning("Attempt {Attempt} failed. Retrying in {WaitTime:F2} seconds...", i + 1,
                        waitTime / 1000.0);
                    await Task.Delay(waitTime, cancellationToken);
                }

                if (!mediaFound)
                {
                    continue;
                }

                if (i == 0)
                {
                    streak += 1;
                    if (streak == 3)
                    {
                        //baseWaitTime *= 0.9; // Reduce wait time if successful on first try
                        //baseWaitTime = Math.Max(baseWaitTime, trueBaseWaitTime);
                    }
                }

                break;
            }

            return (postImages, failedUrls);
        }
    }

    /// <summary>
    ///     Tweets to skip visiting on this rip: those with media among the items already ripped, on a
    ///     <see cref="GalleryUpdateStrategy.NewItemsOnly"/> update. Empty otherwise, as a full diff needs every tweet.
    /// </summary>
    private HashSet<string> GetTweetsToSkip()
    {
        var tweets = new HashSet<string>();
        if (UpdateContext is not { Strategy: GalleryUpdateStrategy.NewItemsOnly } context)
        {
            return tweets;
        }

        foreach (var key in context.KnownItemKeys)
        {
            var indexSeparator = key.LastIndexOf('/');
            if (key.StartsWith(ItemKeyPrefix, StringComparison.Ordinal) && indexSeparator > ItemKeyPrefix.Length)
            {
                tweets.Add(key[ItemKeyPrefix.Length..indexSeparator]);
            }
        }

        return tweets;
    }

    /// <summary>Records the item keys of a tweet's media links, in the order they're added to the rip.</summary>
    private void RecordItemKeys(string postLink, IEnumerable<string> urls)
    {
        if (GetStatusId(postLink) is not { } statusId)
        {
            return;
        }

        var index = _tweetMediaCounts.GetValueOrDefault(statusId);
        foreach (var url in urls)
        {
            // Keyed by FileLink.Url, which RipInfo normalizes from the raw URL. A URL seen before keeps its first key,
            // as RipInfo only keeps the first of repeated URLs
            _itemKeys.TryAdd(FileLink.WithDownloadResolvedFilename(url, FilenameScheme).Url,
                $"{ItemKeyPrefix}{statusId}/{index}");
            index++;
        }

        _tweetMediaCounts[statusId] = index;
    }

    private static string? GetStatusId(string postLink)
    {
        var match = StatusIdRegex().Match(postLink);
        return match.Success ? match.Groups[1].Value : null;
    }

    [GeneratedRegex(@"/status/(\d+)")]
    private static partial Regex StatusIdRegex();
}