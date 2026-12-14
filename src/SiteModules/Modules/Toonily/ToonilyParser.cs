using NicheImageRipper.Sdk.Common.ExtensionMethods;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.SiteParsing;
using NicheImageRipper.SiteModules.Modules.Generic;
using WebDriver = NicheImageRipper.Sdk.Driver.WebDriver;

namespace NicheImageRipper.SiteModules.Modules.Toonily;
public class ToonilyParser : HtmlParser, IHtmlParser, IUpdatableHtmlParser
{
    public static string ParserName => "toonily";
    public static string[] SupportedUrls => ["https://toonily.me/", "https://toonily.com/"];

    // Chapters are only added, so an update only loads the chapters not ripped yet
    public static GalleryUpdateStrategy DefaultUpdateStrategy => GalleryUpdateStrategy.NewItemsOnly;

    public static GalleryUpdateStrategy[] SupportedUpdateStrategies =>
        [GalleryUpdateStrategy.NewItemsOnly, GalleryUpdateStrategy.FullDiff];

    public GalleryUpdateContext? UpdateContext { get; set; }

    private readonly ChapterItemKeys _itemKeys = new();

    public ToonilyParser(WebDriver driver,  Dictionary<string, string> requestHeaders, FilenameScheme filenameScheme = Sdk.Enums.FilenameScheme.Original) : base(driver,  requestHeaders, IHtmlParser.GetFilenameScheme<ToonilyParser>(filenameScheme))
    {
    }

    /// <summary>
    ///     Parses  the HTML for toonily.me and extracts the relevant information necessary for downloading images from the site
    /// </summary>
    /// <returns>A RipInfo object containing the image links and the directory name</returns>
    public override async Task<RipInfo> Parse(CancellationToken cancellationToken = default)
    {
        var soup = await Soupify(cancellationToken: cancellationToken);
        var dirName = soup.SelectSingleNode("//div[@class='post-title']/h1")!.InnerText;
        var chapterList = soup.SelectSingleNode("//ul[@class='main version-chap no-volumn']")!.SelectNodes("./li")!.Select(li =>
        {
            var a = li.SelectSingleNode("./a");
            var href = a!.GetHref();
            var text = a!.InnerText.Trim();
            return (href, text);
        }).Reverse();
        var images = new List<StringFileLinkWrapper>();
        var skip = ChapterItemKeys.GetChaptersToSkip(UpdateContext);
        _itemKeys.Clear();
        foreach (var(chapter, name)in chapterList)
        {
            var chapterKey = ChapterItemKeys.ChapterFromUrl(chapter);
            if (skip.Contains(chapterKey))
            {
                Logger.Debug("Skipping {ChapterName}, already ripped", name);
                continue;
            }

            Logger.Information("Parsing {ChapterName}", name);
            soup = await Soupify(chapter, lazyLoadArgs: new LazyLoadArgs { ScrollBy = true, Increment = 5000, ScrollPauseTime = 1000 }, cancellationToken: cancellationToken);
            var imageList = soup.SelectSingleNode("//div[@class='reading-content']")!.SelectNodes("./div")!.Select(div => div.SelectSingleNode("./img")).Select(img => img!.GetSrc().Trim()).ToList();
            _itemKeys.AddChapter(chapterKey, imageList);
            images.AddRange(imageList.ToStringFileLinks());
        }

        return await RipInfo.FromUrlListAsync(images, dirName, FilenameScheme);
    }

    /// <summary>Pages are keyed by chapter and page index (see <see cref="ChapterItemKeys"/>).</summary>
    public string GetItemKey(FileLink link) => _itemKeys.Get(link);
}