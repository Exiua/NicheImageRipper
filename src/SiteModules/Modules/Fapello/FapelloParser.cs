using NicheImageRipper.Sdk.Common.ExtensionMethods;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.SiteParsing;
using WebDriver = NicheImageRipper.Sdk.Driver.WebDriver;

namespace NicheImageRipper.SiteModules.Modules.Fapello;

public class FapelloParser : HtmlParser, IHtmlParser, IUpdatableHtmlParser
{
    public static string ParserName => "fapello";
    public static string[] SupportedUrls => ["https://fapello.com/"];

    // Posts are only added, so only new ones need downloading by default. A full diff also catches removed posts.
    // Image URLs are permanent, so they are the item keys.
    public static GalleryUpdateStrategy DefaultUpdateStrategy => GalleryUpdateStrategy.NewItemsOnly;

    public static GalleryUpdateStrategy[] SupportedUpdateStrategies =>
        [GalleryUpdateStrategy.NewItemsOnly, GalleryUpdateStrategy.FullDiff];

    // The profile lists posts newest first
    public NewItemPlacement NewItemPlacement => NewItemPlacement.Start;
    public GalleryUpdateContext? UpdateContext { get; set; }

    public FapelloParser(WebDriver driver, Dictionary<string, string> requestHeaders,
                         FilenameScheme filenameScheme = FilenameScheme.Original) : base(driver, requestHeaders,
        IHtmlParser.GetFilenameScheme<FapelloParser>(filenameScheme))
    {
    }

    /// <summary>
    ///     Parses the html for fapello.com and extracts the relevant information necessary for downloading images from the site
    /// </summary>
    /// <returns>A RipInfo object containing the image links and the directory name</returns>
    public override async Task<RipInfo> Parse(CancellationToken cancellationToken = default)
    {
        var soup = await Soupify(lazyLoadArgs: new LazyLoadArgs { ScrollBy = true, Increment = LazyLoadArgs.FineIncrement },
            cancellationToken: cancellationToken);
        var dirName = soup.SelectSingleNodeOrThrow("//h2[@class='font-semibold lg:text-2xl text-lg mb-2 mt-4']")
                          .InnerText;
        var images = soup.SelectSingleNodeOrThrow("//div[@id='content']").SelectNodesOrThrow(".//img")
                         .Select(img => img.GetSrc().Replace("_300px", ""))
                         .Select(dummy => (StringFileLinkWrapper)dummy).ToList();
        return await RipInfo.FromUrlListAsync(images, dirName, FilenameScheme);
    }
}