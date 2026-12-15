using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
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

    public const string ComicInfoFilename = "ComicInfo.xml";
    private const int MinPageNumberDigits = 3;

    /// <summary>nhentai's language tags to ISO 639-1 codes; non-languages like "translated" have none.</summary>
    private static readonly Dictionary<string, string> LanguageCodes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["japanese"] = "ja", ["english"] = "en", ["chinese"] = "zh", ["korean"] = "ko", ["spanish"] = "es",
        ["french"] = "fr", ["german"] = "de", ["italian"] = "it", ["portuguese"] = "pt", ["russian"] = "ru",
        ["polish"] = "pl", ["thai"] = "th", ["vietnamese"] = "vi", ["indonesian"] = "id", ["tagalog"] = "tl",
    };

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
        var imageUrls = GetImageUrls(gallery, cdn);
        Logger.Debug("Gallery {GalleryId} has {Count} pages", galleryId, imageUrls.Count);

        // Laid out to be zipped straight into a .cbz: zero-padded page names so readers sort them right, whatever
        // the filename scheme, plus a ComicInfo.xml carrying the tags
        var links = imageUrls.Select((url, i) => FileLink.WithFilename(url,
                                 GetPageFilename(i, imageUrls.Count, url), FilenameScheme.Original))
                             .ToList();
        links.Add(FileLink.WithFilename(ToDataUrl(BuildComicInfo(gallery, imageUrls.Count)), ComicInfoFilename,
            FilenameScheme.Original, linkInfo: LinkInfo.Base64));

        return await RipInfo.FromUrlListAsync(links.ToStringFileLinkWrapperList(), GetTitle(gallery),
            FilenameScheme.Original);
    }

    private static string GetTitle(Gallery gallery) =>
        gallery.Title?.English ?? gallery.Title?.Pretty ?? gallery.Id.ToString();

    /// <summary>
    ///     A page's filename: its 1-based position zero-padded to at least 3 digits, so the pages sort in reading
    ///     order inside a cbz, plus the extension from its URL.
    /// </summary>
    public static string GetPageFilename(int index, int pageCount, string url)
    {
        var width = Math.Max(MinPageNumberDigits, pageCount.ToString().Length);
        return (index + 1).ToString().PadLeft(width, '0') + Path.GetExtension(new Uri(url).AbsolutePath);
    }

    /// <summary>
    ///     A <c>ComicInfo.xml</c> (the ComicRack schema cbz readers like Komga and Kavita read) holding the gallery's
    ///     title, tags, artists, groups, parodies, characters, language, upload date and page sizes.
    /// </summary>
    public static string BuildComicInfo(Gallery gallery, int pageCount)
    {
        var tags = gallery.Tags.Where(tag => !string.IsNullOrWhiteSpace(tag.Name)).ToList();
        string? Join(string type)
        {
            var names = tags.Where(tag => tag.Type == type).Select(tag => tag.Name!).ToList();
            return names.Count == 0 ? null : string.Join(", ", names);
        }

        var categories = tags.Where(tag => tag.Type == "category").Select(tag => tag.Name!).ToList();
        var language = tags.Where(tag => tag.Type == "language")
                           .Select(tag => LanguageCodes.GetValueOrDefault(tag.Name!))
                           .FirstOrDefault(code => code is not null);
        var uploaded = gallery.UploadDate > 0 ? DateTimeOffset.FromUnixTimeSeconds(gallery.UploadDate) : (DateTimeOffset?)null;
        var artists = Join("artist");
        var title = GetTitle(gallery);
        XNamespace xsi = "http://www.w3.org/2001/XMLSchema-instance";

        // Elements follow the schema's sequence order; empty ones are left out
        var root = new XElement("ComicInfo",
            new XAttribute(XNamespace.Xmlns + "xsi", xsi),
            Element("Title", title),
            Element("Series", title),
            Element("Year", uploaded?.Year),
            Element("Month", uploaded?.Month),
            Element("Day", uploaded?.Day),
            Element("Writer", artists),
            Element("Penciller", artists),
            Element("Genre", Join("category")),
            Element("Tags", Join("tag")),
            Element("Web", $"https://nhentai.net/g/{gallery.Id}/"),
            Element("PageCount", pageCount),
            Element("LanguageISO", language),
            Element("Manga", categories.Any(c => c is "doujinshi" or "manga") ? "YesAndRightToLeft" : null),
            Element("Characters", Join("character")),
            Element("Teams", Join("group")),
            Element("ScanInformation", string.IsNullOrWhiteSpace(gallery.Scanlator) ? null : gallery.Scanlator),
            Element("SeriesGroup", Join("parody")),
            Element("AgeRating", "Adults Only 18+"),
            BuildPages(gallery),
            Element("LocalizedSeries", gallery.Title?.Japanese));
        return new XDeclaration("1.0", "utf-8", null) + Environment.NewLine + root;
    }

    private static XElement? BuildPages(Gallery gallery)
    {
        var pages = gallery.Pages
                           .OrderBy(page => page.Number)
                           .Where(page => !string.IsNullOrEmpty(page.Path))
                           .Select((page, i) => new XElement("Page",
                               new XAttribute("Image", i),
                               i == 0 ? new XAttribute("Type", "FrontCover") : null,
                               page.Width > 0 ? new XAttribute("ImageWidth", page.Width) : null,
                               page.Height > 0 ? new XAttribute("ImageHeight", page.Height) : null))
                           .ToList();
        return pages.Count == 0 ? null : new XElement("Pages", pages);
    }

    private static XElement? Element(string name, object? value) =>
        value is null || (value is string text && string.IsNullOrWhiteSpace(text)) ? null : new XElement(name, value);

    private static string ToDataUrl(string xml) =>
        $"data:application/xml;base64,{Convert.ToBase64String(Encoding.UTF8.GetBytes(xml))}";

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
