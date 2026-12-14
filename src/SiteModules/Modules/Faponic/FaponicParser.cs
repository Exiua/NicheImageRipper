using System.Web;
using NicheImageRipper.Sdk.Common.ExtensionMethods;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.SiteParsing;
using WebDriver = NicheImageRipper.Sdk.Driver.WebDriver;

namespace NicheImageRipper.SiteModules.Modules.Faponic;

public class FaponicParser : HtmlParser, IHtmlParser, IUpdatableHtmlParser
{
    public static string ParserName => "faponic";
    public static string[] SupportedUrls => ["https://faponic.com/"];

    // Posts are only added, so only new ones need fetching by default. A full diff refetches every video post to also
    // catch removed posts.
    public static GalleryUpdateStrategy DefaultUpdateStrategy => GalleryUpdateStrategy.NewItemsOnly;

    public static GalleryUpdateStrategy[] SupportedUpdateStrategies =>
        [GalleryUpdateStrategy.NewItemsOnly, GalleryUpdateStrategy.FullDiff];

    // The profile lists posts newest first
    public NewItemPlacement NewItemPlacement => NewItemPlacement.Start;
    public GalleryUpdateContext? UpdateContext { get; set; }

    /// <summary>Item keys of the video links the last parse returned, by URL.</summary>
    private readonly Dictionary<string, string> _itemKeys = [];

    /// <summary>
    ///     Videos are keyed by their post page (<c>post:{path}</c>), known before the post is loaded, so an update can
    ///     skip loading posts it already ripped. Images are keyed by URL.
    /// </summary>
    public string GetItemKey(FileLink link) => _itemKeys.GetValueOrDefault(link.Url, link.Url);

    public FaponicParser(WebDriver driver, Dictionary<string, string> requestHeaders,
                         FilenameScheme filenameScheme = FilenameScheme.Original) : base(driver, requestHeaders,
        IHtmlParser.GetFilenameScheme<FaponicParser>(filenameScheme))
    {
    }

    /// <summary>
    ///     Parses the html for faponic.com and extracts the relevant information necessary for downloading images from the site
    /// </summary>
    /// <returns>A RipInfo object containing the image links and the directory name</returns>
    public override async Task<RipInfo> Parse(CancellationToken cancellationToken = default)
    {
        var soup = await Soupify(lazyLoadArgs: new LazyLoadArgs { ScrollBy = true, ScrollPauseTime = 1000 },
            cancellationToken: cancellationToken);
        var dirName = soup.SelectSingleNodeOrThrow("//div[@class='author-content']").SelectSingleNodeOrThrow(".//a")
                          .InnerText;
        var posts = soup.SelectSingleNodeOrThrow("//div[@id='content']")
                        .SelectNodesOrThrow(".//div[@class='photo-item col-4-width']");
        var newOnly = UpdateContext?.Strategy == GalleryUpdateStrategy.NewItemsOnly;
        _itemKeys.Clear();
        var images = new List<StringFileLinkWrapper>();
        var videoKeys = new Dictionary<int, string>();
        foreach (var post in posts)
        {
            var video = post.SelectSingleNode(".//a[@class='play-video2']");
            if (video is not null)
            {
                var href = video.GetHref();
                var key = GetPostKey(href);
                if (newOnly && UpdateContext!.IsKnown(key))
                {
                    continue; // Already ripped, no need to load the post
                }

                videoKeys[images.Count] = key;
                images.Add($"video:{href}");
            }
            else
            {
                images.Add(post.SelectSingleNodeOrThrow(".//img").GetSrc());
            }
        }

        foreach (var (i, img)in images.Enumerate())
        {
            if (!img.StartsWith("video:"))
            {
                continue;
            }

            soup = await Soupify(((string)img).Remove("video:"), cancellationToken: cancellationToken);
            var vid = soup.SelectSingleNodeOrThrow("//source").GetSrc();
            images[i] = vid;
            _itemKeys.TryAdd(NormalizeLinkUrl(vid), videoKeys[i]);
        }

        return await RipInfo.FromUrlListAsync(images, dirName, FilenameScheme);
    }

    private static string GetPostKey(string postUrl) => $"post:{new Uri(BaseUri, postUrl).AbsolutePath}";

    private static readonly Uri BaseUri = new("https://faponic.com/");

    /// <summary>The URL as <see cref="FileLink"/> stores it, so <see cref="GetItemKey"/> finds its key.</summary>
    private static string NormalizeLinkUrl(string url)
    {
        url = HttpUtility.HtmlDecode(url.Trim()).Replace("\n", "");
        return url.StartsWith("//") ? $"https:{url}" : url;
    }
}