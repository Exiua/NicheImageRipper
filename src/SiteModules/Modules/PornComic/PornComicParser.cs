using NicheImageRipper.Sdk.Common.ExtensionMethods;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.SiteParsing;
using NicheImageRipper.SiteModules.Modules.Generic;
using WebDriver = NicheImageRipper.Sdk.Driver.WebDriver;

namespace NicheImageRipper.SiteModules.Modules.PornComic;
public class PornComicParser : HtmlParser, IHtmlParser, IUpdatableHtmlParser
{
    public static string ParserName => "porncomic";
    public static string[] SupportedUrls => ["https://www.porncomic.io/"];

    // Chapters are only added, so an update only loads the chapters not ripped yet
    public static GalleryUpdateStrategy DefaultUpdateStrategy => GalleryUpdateStrategy.NewItemsOnly;

    public static GalleryUpdateStrategy[] SupportedUpdateStrategies =>
        [GalleryUpdateStrategy.NewItemsOnly, GalleryUpdateStrategy.FullDiff];

    public GalleryUpdateContext? UpdateContext { get; set; }

    private readonly ChapterItemKeys _itemKeys = new();

    public PornComicParser(WebDriver driver, Dictionary<string, string> requestHeaders, FilenameScheme filenameScheme = FilenameScheme.Original) : base(driver, requestHeaders, IHtmlParser.GetFilenameScheme<PornComicParser>(filenameScheme))
    {
    }

    /// <summary>
    ///     Parses the HTML for porncomic.com and extracts the relevant information necessary for downloading images from the site
    /// </summary>
    /// <returns>A RipInfo object containing the image links and the directory name</returns>
    public override async Task<RipInfo> Parse(CancellationToken cancellationToken = default)
    {
        Driver.AddCookie("wpmanga-adault", "1");
        Driver.Refresh();
        var elementName = await WaitForElement("//ul[@class='sub-chap-list']/li/a", timeout: LongElementTimeout, cancellationToken: cancellationToken);
        if (elementName is null)
        {
            Logger.Warning("No chapters found on the page.");
        }

        var soup = await Soupify(cancellationToken: cancellationToken);
        var dirName = soup.SelectSingleNodeOrThrow("//div[@class='post-title']/h1").InnerText;
        var chapterContainer = soup.SelectSingleNode("//ul[@class='main version-chap no-volumn']") ?? soup.SelectSingleNodeOrThrow("//ul[@class='sub-chap-list']");
        var chapters = chapterContainer.SelectNodesOrThrow("./li").Select(li => li.SelectSingleNodeOrThrow("./a")).Select(a => a.GetHref());
        var lazyLoadArgs = new LazyLoadArgs
        {
            ScrollBy = true,
            Increment = LazyLoadArgs.FineIncrement
        };
        var images = new List<StringFileLinkWrapper>();
        var skip = ChapterItemKeys.GetChaptersToSkip(UpdateContext);
        _itemKeys.Clear();
        foreach (var chapter in chapters)
        {
            var chapterKey = ChapterItemKeys.ChapterFromUrl(chapter);
            if (skip.Contains(chapterKey))
            {
                Logger.Debug("Skipping chapter {ChapterUrl}, already ripped", chapter);
                continue;
            }

            Logger.Information("Parsing chapter: {ChapterUrl}", chapter);
            soup = await Soupify(chapter, xpath: "//div[@class='reading-content']/div/img", delay: 250, cancellationToken: cancellationToken);
            var imgs = soup.SelectSingleNodeOrThrow("//div[@class='reading-content']").SelectNodesOrThrow("./div").Select(div => div.SelectSingleNodeOrThrow("./img")).Select(img => img.GetAttributeValue("data-src").Trim()).ToList();
            _itemKeys.AddChapter(chapterKey, imgs);
            images.AddRange(imgs.ToStringFileLinks());
        }

        return await RipInfo.FromUrlListAsync(images, dirName, FilenameScheme);
    }

    /// <summary>Pages are keyed by chapter and page index (see <see cref="ChapterItemKeys"/>).</summary>
    public string GetItemKey(FileLink link) => _itemKeys.Get(link);
}