using NicheImageRipper.Sdk.Common.ExtensionMethods;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.SiteParsing;
using WebDriver = NicheImageRipper.Sdk.Driver.WebDriver;

namespace NicheImageRipper.SiteModules.Modules.Meijuntu;

public class MeijuntuParser : HtmlParser, IHtmlParser
{
    public static string ParserName => "meijuntu";
    public static string[] SupportedUrls => ["https://meijuntu.com/"];

    public MeijuntuParser(WebDriver driver, Dictionary<string, string> requestHeaders,
                          FilenameScheme filenameScheme = FilenameScheme.Original) : base(driver, requestHeaders,
        IHtmlParser.GetFilenameScheme<MeijuntuParser>(filenameScheme))
    {
    }

    /// <summary>
    ///     Parses the HTML for meijuntu.com and extracts the relevant information necessary for downloading images from the site
    /// </summary>
    /// <returns>A RipInfo object containing the image links and the directory name</returns>
    public override async Task<RipInfo> Parse(CancellationToken cancellationToken = default)
    {
        var soup = await Soupify(cancellationToken: cancellationToken);
        var dirName = soup.SelectSingleNodeOrThrow("//h1[@class='title']").InnerText;
        var pageCount = soup.SelectSingleNodeOrThrow("//div[@id='pages']").SelectNodesOrThrow("./a")[^2].InnerText
                            .ParseInt();
        var baseUrl = CurrentUrl.Remove(".html");
        var images = new List<StringFileLinkWrapper>();
        for (var i = 0; i < pageCount; i++)
        {
            var img = soup.SelectSingleNodeOrThrow("//div[@class='pictures']/img").GetSrc();
            images.Add(img);
            if (i != pageCount - 1)
            {
                soup = await Soupify($"{baseUrl}-{i + 2}.html", cancellationToken: cancellationToken);
            }

            await Sleep(UiSettleDelay, cancellationToken);
        }

        return await RipInfo.FromUrlListAsync(images, dirName, FilenameScheme);
    }
}