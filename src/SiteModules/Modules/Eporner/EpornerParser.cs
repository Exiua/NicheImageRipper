using System.Web;
using HtmlAgilityPack;
using NicheImageRipper.Sdk.Common.ExtensionMethods;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.Exceptions;
using NicheImageRipper.Sdk.SiteParsing;
using WebDriver = NicheImageRipper.Sdk.Driver.WebDriver;

namespace NicheImageRipper.SiteModules.Modules.Eporner;

public class EpornerParser : HtmlParser, IHtmlParser, IUpdatableHtmlParser
{
    public static string ParserName => "eporner";
    public static string[] SupportedUrls => ["https://www.eporner.com/"];

    // Videos and galleries are only added, so an update only loads the ones not ripped yet. A full diff loads them
    // all again, to also catch removed ones.
    public static GalleryUpdateStrategy DefaultUpdateStrategy => GalleryUpdateStrategy.NewItemsOnly;

    public static GalleryUpdateStrategy[] SupportedUpdateStrategies =>
        [GalleryUpdateStrategy.NewItemsOnly, GalleryUpdateStrategy.FullDiff];

    // Profiles list uploads newest first
    public NewItemPlacement NewItemPlacement => NewItemPlacement.Start;
    public GalleryUpdateContext? UpdateContext { get; set; }

    private const string GalleryKeyPrefix = "gallery:";

    /// <summary>Item keys of the links the last <see cref="Parse"/> returned, by URL.</summary>
    private readonly Dictionary<string, string> _itemKeys = [];

    public EpornerParser(WebDriver driver, Dictionary<string, string> requestHeaders,
                         FilenameScheme filenameScheme = FilenameScheme.Original) : base(driver, requestHeaders,
        IHtmlParser.GetFilenameScheme<EpornerParser>(filenameScheme))
    {
    }

    /// <summary>
    ///     Parses the html for eporner.com and extracts the relevant information necessary for downloading images from the site
    /// </summary>
    /// <returns>A RipInfo object containing the image links and the directory name</returns>
    public override async Task<RipInfo> Parse(CancellationToken cancellationToken = default)
    {
        const string domainUrl = "https://www.eporner.com";
        _itemKeys.Clear();
        var newOnly = UpdateContext?.Strategy == GalleryUpdateStrategy.NewItemsOnly;
        var lazyLoadArgs = new LazyLoadArgs
        {
            ScrollBy = true,
            Increment = LazyLoadArgs.FineIncrement,
            ScrollPauseTime = 250
        };
        var soup = await Soupify(lazyLoadArgs: lazyLoadArgs, cancellationToken: cancellationToken);
        string dirName;
        var images = new List<StringFileLinkWrapper>();
        if (CurrentUrl.Contains("/profile/"))
        {
            var baseUrl = CurrentUrl.Split("/")[..5].Join("/");
            dirName = soup.SelectSingleNodeOrThrow("//div[@id='pprofiletopinfo']//h1").InnerText;
            var headers = soup.SelectSingleNodeOrThrow("//div[@id='pnavtop']").SelectNodesOrThrow("./a");
            var profileSections = EpornerProfileSections.None;
            foreach (var header in headers)
            {
                switch (header.InnerText)
                {
                    case "Videos":
                        profileSections |= EpornerProfileSections.Videos;
                        break;
                    case "Pics / GIFs":
                        profileSections |= EpornerProfileSections.Images;
                        break;
                    case "Playlists":
                        profileSections |= EpornerProfileSections.Playlists;
                        break;
                }
            }

            var posts = new List<string>();

            #region Extract Videos

            if (profileSections.HasFlag(EpornerProfileSections.Videos))
            {
                await ExtractFromListView(baseUrl, "uploaded-videos", "streameventsday showAll", posts,
                    cancellationToken: cancellationToken);
                // if (profileSections.HasFlag(EpornerProfileSections.Playlists))
                // {
                //     await ExtractFromListView(baseUrl, "playlists", "streameventsday showAll", posts);
                // }
                foreach (var post in posts)
                {
                    var key = GetVideoKey(post);
                    if (newOnly && UpdateContext!.IsKnown(key))
                    {
                        Logger.Debug("Skipping video {post}, ripped before", post);
                        continue;
                    }

                    Logger.Information("Parsing video: {post}", post);
                    soup = await Soupify(post, lazyLoadArgs: lazyLoadArgs, cancellationToken: cancellationToken);
                    var downloadLink = ExtractVideoDownloadLink(soup);
                    RecordKey(downloadLink, key);
                    images.Add(downloadLink);
                }
            }

            #endregion

            #region Extract Images

            posts.Clear();
            if (profileSections.HasFlag(EpornerProfileSections.Images))
            {
                await ExtractFromListView(baseUrl, "uploaded-pics", "streameventsday photosgrid showAll", posts,
                    cancellationToken: cancellationToken);
                var knownGalleries = newOnly ? GetKnownGalleries(UpdateContext!) : new HashSet<string>();
                foreach (var post in posts)
                {
                    var gallery = GetGalleryId(post);
                    if (knownGalleries.Contains(gallery))
                    {
                        Logger.Debug("Skipping gallery {post}, ripped before", post);
                        continue;
                    }

                    Logger.Information("Parsing gallery: {post}", post);
                    soup = await Soupify(post, lazyLoadArgs: lazyLoadArgs, cancellationToken: cancellationToken);
                    var postImages = soup.SelectSingleNodeOrThrow("//div[@class='photosgrid gallerygrid']")
                                         .SelectNodesOrThrow("./div")
                                         .Select(div => div.SelectSingleNodeOrThrow(".//img").GetSrc())
                                         .Select(ExtractFullImageLink).ToList();
                    foreach (var (i, image) in postImages.Enumerate())
                    {
                        RecordKey(image, $"{GalleryKeyPrefix}{gallery}/{i}");
                    }

                    images.AddRange(postImages.ToStringFileLinks());
                }
            }

            #endregion
        }
        else if (CurrentUrl.Contains("/video-") || CurrentUrl.Contains("/hd-porn/"))
        {
            dirName = soup.SelectSingleNodeOrThrow("//div[@id='video-info']/h1").InnerText;
            var downloadLink = ExtractVideoDownloadLink(soup);
            RecordKey(downloadLink, GetVideoKey(CurrentUrl));
            images.Add(downloadLink);
        }
        else
        {
            var e = new RipperException("Unknown Eporner URL type");
            Logger.Error(e, "Unknown Eporner URL type: {CurrentUrl}", CurrentUrl);
            throw e;
        }

        return await RipInfo.FromUrlListAsync(images, dirName, FilenameScheme);

        // ReSharper disable once VariableHidesOuterVariable
        string ExtractVideoDownloadLink(HtmlNode soup)
        {
            var downloads = soup.SelectSingleNodeOrThrow("//div[@id='hd-porn-dload']").SelectNodesOrThrow(".//span");
            string downloadLink;
            if (downloads.Count > 1)
            {
                var secondLast = downloads[^2];
                if (secondLast.GetAttributeValue("class") == "download-av1")
                {
                    downloadLink = secondLast.SelectSingleNodeOrThrow("./a").GetHref();
                }
                else
                {
                    var last = downloads[^1];
                    downloadLink = last.SelectSingleNodeOrThrow("./a").GetHref();
                }
            }
            else
            {
                var last = downloads[^1];
                downloadLink = last.SelectSingleNodeOrThrow("./a").GetHref();
            }

            return $"https://www.eporner.com{downloadLink}";
        }

        string ExtractFullImageLink(string imageLink)
        {
            var parts = imageLink.Split("/");
            var baseLink = parts[..^1].Join("/");
            var filename = parts[^1];
            var extension = filename.Split(".")[^1];
            filename = filename.Split("_")[0];
            var link = $"{baseLink}/{filename}.{extension}";
            return link;
        }

        async Task ExtractFromListView(string baseUrl, string section, string divClass, List<string> posts,
                                       CancellationToken cancellationToken = default)
        {
            // ReSharper disable once VariableHidesOuterVariable
            var soup = await Soupify($"{baseUrl}/{section}/", lazyLoadArgs: lazyLoadArgs,
                cancellationToken: cancellationToken);
            while (true)
            {
                var links = soup.SelectSingleNodeOrThrow($"//div[@class='{divClass}']")
                                .SelectNodesOrThrow("./div[contains(@class, 'mb')]").Select(div =>
                                     domainUrl + div.SelectSingleNodeOrThrow(".//a").GetHref());
                posts.AddRange(links);
                var nextPage = soup.SelectSingleNode("//a[@class='nmnext']");
                if (nextPage is null)
                {
                    break;
                }

                var nextPageUrl = nextPage.GetHref();
                soup = await Soupify($"{domainUrl}{nextPageUrl}", cancellationToken: cancellationToken);
            }
        }
    }

    /// <summary>
    ///     Videos are keyed by id (<c>video:&lt;id&gt;</c>), as download links aren't guaranteed to stay the same.
    ///     Gallery images are keyed by gallery id and position (<c>gallery:&lt;id&gt;/&lt;index&gt;</c>), so an update
    ///     can tell which galleries were ripped before without loading them.
    /// </summary>
    public string GetItemKey(FileLink link) => _itemKeys.GetValueOrDefault(link.Url, link.Url);

    /// <summary>
    ///     Records a link's key under the URL its <see cref="FileLink"/> will have. A URL seen before keeps its first
    ///     key, as RipInfo only keeps the first of repeated URLs.
    /// </summary>
    private void RecordKey(string url, string key)
    {
        url = HttpUtility.HtmlDecode(url.Trim());
        _itemKeys.TryAdd(url.StartsWith("//") ? $"https:{url}" : url, key);
    }

    /// <summary>A video's key from its page URL (<c>/video-&lt;id&gt;/...</c> or <c>/hd-porn/&lt;id&gt;/...</c>).</summary>
    private static string GetVideoKey(string videoUrl)
    {
        var segments = new Uri(videoUrl).AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var id = segments switch
        {
            [var first, ..] when first.StartsWith("video-") => first["video-".Length..],
            ["hd-porn", var second, ..] => second,
            _ => string.Join('/', segments),
        };
        return $"video:{id}";
    }

    /// <summary>A gallery's id from its URL (<c>/gallery/&lt;id&gt;/...</c>), or its path if it doesn't match.</summary>
    private static string GetGalleryId(string galleryUrl)
    {
        var segments = new Uri(galleryUrl).AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return segments is ["gallery", var id, ..] ? id : string.Join('/', segments);
    }

    /// <summary>Galleries with images among the items already ripped.</summary>
    private static HashSet<string> GetKnownGalleries(GalleryUpdateContext context)
    {
        var galleries = new HashSet<string>();
        foreach (var key in context.KnownItemKeys)
        {
            var indexSeparator = key.LastIndexOf('/');
            if (key.StartsWith(GalleryKeyPrefix, StringComparison.Ordinal) && indexSeparator > GalleryKeyPrefix.Length)
            {
                galleries.Add(key[GalleryKeyPrefix.Length..indexSeparator]);
            }
        }

        return galleries;
    }
}