using System.Text.RegularExpressions;
using HtmlAgilityPack;
using NicheImageRipper.Sdk.Common.ExtensionMethods;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.SiteParsing;
using WebDriver = NicheImageRipper.Sdk.Driver.WebDriver;

namespace NicheImageRipper.SiteModules.Modules.XCancel;

public partial class XCancelParser : HtmlParser, IHtmlParser, IUpdatableHtmlParser
{
    public static string ParserName => "xcancel";
    public static string[] SupportedUrls => ["https://xcancel.com/"];

    private const string ItemKeyPrefix = "post:";

    // Tweets are only added, so stopping at the tweets ripped before is the default. A full diff pages through every
    // tweet to also catch deleted ones
    public static GalleryUpdateStrategy DefaultUpdateStrategy => GalleryUpdateStrategy.NewItemsOnly;

    public static GalleryUpdateStrategy[] SupportedUpdateStrategies =>
        [GalleryUpdateStrategy.NewItemsOnly, GalleryUpdateStrategy.FullDiff];

    // The media timeline lists the newest tweets first
    public NewItemPlacement NewItemPlacement => NewItemPlacement.Start;
    public GalleryUpdateContext? UpdateContext { get; set; }

    /// <summary>Item keys of the links the last parse returned, by URL.</summary>
    private readonly Dictionary<string, string> _itemKeys = [];

    /// <summary>
    ///     Media is keyed by its tweet and position (<c>post:{statusId}/{index}</c>), the same as
    ///     <c>TwitterParser</c>'s, as the proxied media and video URLs depend on the instance.
    /// </summary>
    public string GetItemKey(FileLink link) => _itemKeys.GetValueOrDefault(link.Url, link.Url);

    public XCancelParser(WebDriver driver, Dictionary<string, string> requestHeaders,
                         FilenameScheme filenameScheme = FilenameScheme.Original) : base(driver, requestHeaders,
        IHtmlParser.GetFilenameScheme<XCancelParser>(filenameScheme))
    {
    }

    private static int GenerateDelay()
    {
        return Random.Shared.Next(1000, 3500); // Random delay between 1 and 3.5 seconds
    }

    /// <summary>
    ///     Parses  the HTML for site and extracts the relevant information necessary for downloading images from the site
    /// </summary>
    /// <returns>A RipInfo object containing the image links and the directory name</returns>
    public override async Task<RipInfo> Parse(CancellationToken cancellationToken = default)
    {
        var baseUrl = CurrentUrl.Split("/").Take(4).Join('/') + "/media";
        if (!CurrentUrl.Contains("/media"))
        {
            CurrentUrl = baseUrl;
        }

        // TODO: Add anti-bot page detection handling
        var soup = await SolveParse(cancellationToken: cancellationToken);
        await Task.Delay(GenerateDelay()); // Delay to avoid overwhelming the server
        var dirName =
            soup.SelectSingleNodeOrThrow("//a[@class='profile-card-username']")
                .InnerText[1..]; // Skip the '@' at the start
        _itemKeys.Clear();
        var knownTweets = GetTweetsToSkip();
        var images = new List<StringFileLinkWrapper>();
        var page = 1;
        while (true)
        {
            Logger.Information("Parsing page {page}", page);
            page++;
            var timeline = soup.SelectSingleNodeOrThrow("//div[@class='timeline']")
                               .SelectNodesSafe("./div[@class='timeline-item ']"); // Class name has a trailing space
            var pageHasNewTweets = false;
            var pageHasKnownTweets = false;
            foreach (var div in timeline)
            {
                var imgs = div.SelectNodesSafe(".//a[@class='still-image']").Select(a => a.GetHref()).ToList();
                images.AddRange(imgs.ToStringFileLinks());
                var video = div.SelectSingleNode(".//video/source")?.GetSrc();
                if (video is not null)
                {
                    images.Add(video);
                    imgs.Add(video);
                }

                var statusId = GetStatusId(div);
                RecordItemKeys(statusId, imgs);
                var pinned = div.SelectSingleNode(".//div[contains(@class, 'pinned')]") is not null;
                if (imgs.Count > 0 && !pinned)
                {
                    var known = statusId is not null && knownTweets.Contains(statusId);
                    pageHasKnownTweets |= known;
                    pageHasNewTweets |= !known;
                }
            }

            var nextButton = soup.SelectSingleNode("//div[@class='show-more']/a");
            if (nextButton is null)
            {
                break;
            }

            // Tweets are listed newest first, so after a whole page of tweets ripped before the rest are older and
            // were too. A page that is only partly known may still have new tweets, so the next page is checked
            if (pageHasKnownTweets && !pageHasNewTweets)
            {
                Logger.Information("Reached tweets ripped before; not loading more pages");
                break;
            }

            var nextUrl = nextButton.GetHref();
            CurrentUrl = $"{baseUrl}{nextUrl}";
            soup = await SolveParse(cancellationToken: cancellationToken);
            var multiplier = page % 10 == 0 ? 10 : 1; // Increase delay every 10 pages to avoid overwhelming the server
            await Task.Delay(GenerateDelay() * multiplier, cancellationToken); // Delay to avoid overwhelming the server
        }

        return await RipInfo.FromUrlListAsync(images, dirName, FilenameScheme);
    }

    /// <summary>
    ///     Tweets with media among the items already ripped, on a <see cref="GalleryUpdateStrategy.NewItemsOnly"/>
    ///     update, where paging can stop. Empty otherwise, as a full diff needs every tweet.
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
    private void RecordItemKeys(string? statusId, List<string> urls)
    {
        if (statusId is null)
        {
            return;
        }

        foreach (var (i, url) in urls.Enumerate())
        {
            // Keyed by FileLink.Url, which RipInfo normalizes from the raw URL. A URL seen before keeps its first key,
            // as RipInfo only keeps the first of repeated URLs
            _itemKeys.TryAdd(FileLink.WithDownloadResolvedFilename(url, FilenameScheme).Url,
                $"{ItemKeyPrefix}{statusId}/{i}");
        }
    }

    /// <summary>The id of a timeline item's tweet, from its <c>/user/status/{id}#m</c> link.</summary>
    private static string? GetStatusId(HtmlNode timelineItem)
    {
        var href = timelineItem.SelectSingleNode(".//a[@class='tweet-link']")?.GetHref();
        if (href is null)
        {
            return null;
        }

        var match = StatusIdRegex().Match(href);
        return match.Success ? match.Groups[1].Value : null;
    }

    [GeneratedRegex(@"/status/(\d+)")]
    private static partial Regex StatusIdRegex();
}