using System.Text.RegularExpressions;
using NHentaiApi;
using NHentaiApi.Models;
using NHentaiApi.Models.Responses;
using NicheImageRipper.Sdk.Common.ExtensionMethods;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.Exceptions;
using NicheImageRipper.Sdk.SiteParsing;
using WebDriver = NicheImageRipper.Sdk.Driver.WebDriver;

namespace NicheImageRipper.SiteModules.Modules.NHentai;

public partial class NHentaiParser : HtmlParser, IHtmlParser
{
    public static string ParserName => "nhentai";
    public static string[] SupportedUrls { get; } = ["https://nhentai.net"];

    // Everything comes from the API
    protected override bool RequiresNavigation => false;

    public NHentaiParser(WebDriver driver, Dictionary<string, string> requestHeaders,
                         FilenameScheme filenameScheme = FilenameScheme.Original) : base(driver, requestHeaders,
        IHtmlParser.GetFilenameScheme<NHentaiParser>(filenameScheme))
    {
    }

    /// <summary>
    ///     Gets a gallery's pages from the nhentai API. Uses the API key from the site config when there is one, for
    ///     higher rate limits; the client paces requests to the documented limits and backs off on 429s.
    /// </summary>
    /// <returns>A RipInfo object containing the image links and the directory name</returns>
    public override async Task<RipInfo> Parse(CancellationToken cancellationToken = default)
    {
        var galleryId = GetGalleryId(GivenUrl) ??
                        throw new RipperException($"Unable to find a gallery id in {GivenUrl}");
        var apiKey = Config.GetSiteConfig(ParserName)?.Key;
        // NHentaiUserAgentRule supplies the app User-Agent the API asks for
        var userAgent = UserAgentRuleRegistry.Resolve("https://nhentai.net/api/v2", Config.UserAgent);
        using var client = new NHentaiClient(string.IsNullOrWhiteSpace(apiKey) ? null : apiKey, userAgent,
            maxBackoff: Config.GetMaxBackoff(ParserName));

        var gallery = EnsureSuccess(await client.GetGalleryAsync(galleryId, cancellationToken: cancellationToken),
            $"gallery {galleryId}");
        var cdn = EnsureSuccess(await client.GetCdnConfigAsync(cancellationToken), "CDN servers");
        var images = GetImageUrls(gallery, cdn).ToStringFileLinkWrapperList();
        Logger.Debug("Gallery {GalleryId} has {Count} pages", galleryId, images.Count);

        var dirName = gallery.Title?.English ?? gallery.Title?.Pretty ?? galleryId.ToString();
        return await RipInfo.FromUrlListAsync(images, dirName, FilenameScheme);
    }

    /// <summary>The gallery id in a gallery or reader URL, e.g. <c>https://nhentai.net/g/123456/7/</c>.</summary>
    public static int? GetGalleryId(string url)
    {
        var match = GalleryIdRegex().Match(url);
        return match.Success && int.TryParse(match.Groups[1].Value, out var id) ? id : null;
    }

    /// <summary>
    ///     Full page image URLs: a CDN server plus each page's path, as the API docs require; paths must not be
    ///     altered and servers must not be hardcoded. Pages are spread across the servers.
    /// </summary>
    public static List<string> GetImageUrls(Gallery gallery, CdnConfig cdn)
    {
        if (cdn.ImageServers.Count == 0)
        {
            throw new RipperException("The nhentai API listed no image servers");
        }

        return gallery.Pages
                      .OrderBy(page => page.Number)
                      .Where(page => !string.IsNullOrEmpty(page.Path))
                      .Select((page, i) =>
                          $"{cdn.ImageServers[i % cdn.ImageServers.Count].TrimEnd('/')}/{page.Path!.TrimStart('/')}")
                      .ToList();
    }

    private T EnsureSuccess<T>(GetResponse<T> response, string what)
    {
        if (response.IsSuccess)
        {
            return response.Data!;
        }

        if (response.IsRateLimited)
        {
            throw new RipperException(
                $"Still rate limited by the nhentai API after retrying while getting {what}; retry after {response.RetryAfter}");
        }

        Logger.Error(response.Exception, "nhentai API error getting {What}: {Message}", what, response.Message);
        throw new RipperException($"Unable to get {what} from the nhentai API: {response.Message}");
    }

    [GeneratedRegex(@"nhentai\.net/g/(\d+)")]
    private static partial Regex GalleryIdRegex();
}
