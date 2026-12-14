using NicheImageRipper.Sdk.Common.ExtensionMethods;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.SiteParsing;
using NicheImageRipper.SiteModules.Modules.Generic;
using WebDriver = NicheImageRipper.Sdk.Driver.WebDriver;

namespace NicheImageRipper.SiteModules.Modules.MangaPark;
public class MangaParkParser : HtmlParser, IHtmlParser, IUpdatableHtmlParser
{
    public static string ParserName => "mangapark";
    public static string[] SupportedUrls => ["https://mangapark.net/"];

    // Chapters are only added, so an update only loads the chapters not ripped yet
    public static GalleryUpdateStrategy DefaultUpdateStrategy => GalleryUpdateStrategy.NewItemsOnly;

    public static GalleryUpdateStrategy[] SupportedUpdateStrategies =>
        [GalleryUpdateStrategy.NewItemsOnly, GalleryUpdateStrategy.FullDiff];

    public GalleryUpdateContext? UpdateContext { get; set; }

    private readonly ChapterItemKeys _itemKeys = new();

    public MangaParkParser(WebDriver driver,  Dictionary<string, string> requestHeaders, FilenameScheme filenameScheme = FilenameScheme.Original) : base(driver,  requestHeaders, IHtmlParser.GetFilenameScheme<MangaParkParser>(filenameScheme))
    {
    }

    /// <summary>
    ///     Parses the HTML for mangapark.net and extracts the relevant information necessary for downloading images from the site
    /// </summary>
    /// <returns>A RipInfo object containing the image links and the directory name</returns>
    public override async Task<RipInfo> Parse(CancellationToken cancellationToken = default)
    {
        List<Dictionary<string, string>> cookies = [new()
        {
            ["name"] = "nsfw",
            ["value"] = "2"
        }

        ];
        var soup = await SolveParseAddCookies(cookies: cookies, cancellationToken: cancellationToken);
        Driver.SetCookie("nsfw", "2");
        ;
        var dirName = soup.SelectSingleNodeOrThrow("//h3[@class='text-lg md:text-2xl font-bold']/a").InnerText;
        var chapterList = soup.SelectSingleNodeOrThrow("//div[@data-name='chapter-list']").SelectNodesOrThrow("./div")[1].SelectSingleNodeOrThrow("./div/div").SelectNodesOrThrow("./div").Select(div => div.SelectSingleNodeOrThrow(".//a").GetHref()).Reverse();
        var images = new List<StringFileLinkWrapper>();
        var skip = ChapterItemKeys.GetChaptersToSkip(UpdateContext);
        _itemKeys.Clear();
        foreach (var chapter in chapterList)
        {
            var chapterUrl = $"https://mangapark.net{chapter}";
            var chapterKey = ChapterItemKeys.ChapterFromUrl(chapterUrl);
            if (skip.Contains(chapterKey))
            {
                Logger.Debug("Skipping chapter {ChapterUrl}, already ripped", chapterUrl);
                continue;
            }

            Logger.Debug("Parsing chapter {ChapterUrl}", chapterUrl);
            soup = await Soupify(chapterUrl, xpath: "//div[@data-name='image-item']", cancellationToken: cancellationToken);
            var pages = soup.SelectNodesOrThrow("//div[@data-name='image-item']").Select(div => div.SelectSingleNodeOrThrow(".//img").GetSrc()).ToList();
            _itemKeys.AddChapter(chapterKey, pages);
            images.AddRange(pages.ToStringFileLinks());
        }

        return await RipInfo.FromUrlListAsync(images, dirName, FilenameScheme);
    }

    /// <summary>Pages are keyed by chapter and page index (see <see cref="ChapterItemKeys"/>).</summary>
    public string GetItemKey(FileLink link) => _itemKeys.Get(link);
}