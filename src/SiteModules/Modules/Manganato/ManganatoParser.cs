using NicheImageRipper.Sdk.Common.ExtensionMethods;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.SiteParsing;
using NicheImageRipper.SiteModules.Modules.Generic;
using WebDriver = NicheImageRipper.Sdk.Driver.WebDriver;

namespace NicheImageRipper.SiteModules.Modules.Manganato;

public class ManganatoParser : HtmlParser, IHtmlParser, IMultiSiteHtmlParser, IUpdatableHtmlParser
{
    public static string ParserName => "manganato";
    public static string[] AdditionalParserNames { get; } = ["chapmanganato"];
    public static string[] SupportedUrls { get; } = ["https://readmanganato.com/", "https://manganato.com/"];

    // Chapters are only added, so an update only loads the chapters not ripped yet
    public static GalleryUpdateStrategy DefaultUpdateStrategy => GalleryUpdateStrategy.NewItemsOnly;

    public static GalleryUpdateStrategy[] SupportedUpdateStrategies =>
        [GalleryUpdateStrategy.NewItemsOnly, GalleryUpdateStrategy.FullDiff];

    public GalleryUpdateContext? UpdateContext { get; set; }

    private readonly ChapterItemKeys _itemKeys = new();

    public ManganatoParser(WebDriver driver, Dictionary<string, string> requestHeaders,
                           FilenameScheme filenameScheme = FilenameScheme.Original) : base(driver, requestHeaders,
        IHtmlParser.GetFilenameScheme<ManganatoParser>(filenameScheme))
    {
    }

    /// <summary>
    ///     Parses the HTML for manganato.com and extracts the relevant information necessary for downloading images from the site
    /// </summary>
    /// <returns>A RipInfo object containing the image links and the directory name</returns>
    public override async Task<RipInfo> Parse(CancellationToken cancellationToken = default)
    {
        var soup = await Soupify(cancellationToken: cancellationToken);
        var dirName = soup.SelectSingleNodeOrThrow("//div[@class='story-info-right']").SelectSingleNodeOrThrow(".//h1")
                          .InnerText;
        // The list is newest first. Start at the first chapter not ripped yet and follow the next chapter links
        var skip = ChapterItemKeys.GetChaptersToSkip(UpdateContext);
        var nextChapter = soup.SelectSingleNodeOrThrow("//ul[@class='row-content-chapter']").SelectNodesOrThrow("./li")
                              .Reverse()
                              .Select(li => li.SelectSingleNode(".//a"))
                              .FirstOrDefault(a => a is null || !skip.Contains(ChapterItemKeys.ChapterFromUrl(a.GetHref())));
        var images = new List<StringFileLinkWrapper>();
        _itemKeys.Clear();
        var counter = 1;
        while (nextChapter is not null)
        {
            var chapterUrl = nextChapter.GetHref();
            var chapterKey = ChapterItemKeys.ChapterFromUrl(chapterUrl);
            soup = await Soupify(chapterUrl, cancellationToken: cancellationToken);
            nextChapter = soup.SelectSingleNode("//a[@class='navi-change-chapter-btn-next a-h']");
            if (skip.Contains(chapterKey))
            {
                Logger.Debug("Skipping chapter {ChapterUrl}, already ripped", chapterUrl);
                continue;
            }

            Logger.Information($"Parsing Chapter {counter}");
            counter += 1;
            var chapterImages = soup.SelectSingleNodeOrThrow("//div[@class='container-chapter-reader']")
                                    .SelectNodesOrThrow(".//img").Select(img => img.GetSrc()).ToList();
            _itemKeys.AddChapter(chapterKey, chapterImages);
            images.AddRange(chapterImages.ToStringFileLinks());
        }

        return await RipInfo.FromUrlListAsync(images, dirName, FilenameScheme);
    }

    /// <summary>Pages are keyed by chapter and page index (see <see cref="ChapterItemKeys"/>).</summary>
    public string GetItemKey(FileLink link) => _itemKeys.Get(link);
}