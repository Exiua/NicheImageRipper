using NicheImageRipper.Sdk.Common.ExtensionMethods;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.SiteParsing;
using WebDriver = NicheImageRipper.Sdk.Driver.WebDriver;

namespace NicheImageRipper.SiteModules.Modules.EroMe;

public class EroMeParser : HtmlParser, IHtmlParser
{
    public static string ParserName => "erome";
    public static string[] SupportedUrls => ["https://www.erome.com/"];

    public EroMeParser(WebDriver driver, Dictionary<string, string> requestHeaders,
                       FilenameScheme filenameScheme = FilenameScheme.Original) : base(driver, requestHeaders,
        IHtmlParser.GetFilenameScheme<EroMeParser>(filenameScheme))
    {
    }

    /// <summary>
    ///     Parses the html for erome.com and extracts the relevant information necessary for downloading images from the site
    /// </summary>
    /// <returns>A RipInfo object containing the image links and the directory name</returns>
    public override async Task<RipInfo> Parse(CancellationToken cancellationToken = default)
    {
        var soup = await Soupify(lazyLoadArgs: new LazyLoadArgs { Increment = LazyLoadArgs.FineIncrement, ScrollBy = true },
            cancellationToken: cancellationToken);
        var dirName = soup.SelectSingleNodeOrThrow("//h1").InnerText;
        var posts = soup.SelectNodesOrThrow("//div[@class='col-sm-12 page-content']")[1].SelectNodesOrThrow("./div");
        var images = new List<StringFileLinkWrapper>();
        foreach (var post in posts)
        {
            var img = post.SelectSingleNode(".//img");
            if (img is not null)
            {
                var url = img.GetSrc();
                images.Add(url);
                continue;
            }

            var vid = post.SelectSingleNode(".//video");
            if (vid is not null)
            {
                var url = vid.SelectSingleNodeOrThrow(".//source").GetSrc();
                images.Add(url);
            }
        }

        return await RipInfo.FromUrlListAsync(images, dirName, FilenameScheme);
    }
}