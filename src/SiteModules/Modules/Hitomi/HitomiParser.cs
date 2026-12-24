using System.Text;
using System.Xml.Linq;
using NicheImageRipper.Sdk.Common.ExtensionMethods;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.Exceptions;
using NicheImageRipper.Sdk.SiteParsing;
using WebDriver = NicheImageRipper.Sdk.Driver.WebDriver;

namespace NicheImageRipper.SiteModules.Modules.Hitomi;

public class HitomiParser : HtmlParser, IHtmlParser
{
    public static string ParserName => "hitomi";
    public static string[] SupportedUrls { get; } = ["https://hitomi.la/"];

    public const string ComicInfoFilename = "ComicInfo.xml";
    private const int MinPageNumberDigits = 3;

    /// <summary>hitomi's language names to ISO 639-1 codes.</summary>
    private static readonly Dictionary<string, string> LanguageCodes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["japanese"] = "ja", ["english"] = "en", ["chinese"] = "zh", ["korean"] = "ko", ["spanish"] = "es",
        ["french"] = "fr", ["german"] = "de", ["italian"] = "it", ["portuguese"] = "pt", ["russian"] = "ru",
        ["polish"] = "pl", ["thai"] = "th", ["vietnamese"] = "vi", ["indonesian"] = "id", ["tagalog"] = "tl",
        ["ukrainian"] = "uk", ["turkish"] = "tr", ["arabic"] = "ar", ["hungarian"] = "hu", ["czech"] = "cs",
        ["dutch"] = "nl", ["danish"] = "da", ["finnish"] = "fi", ["swedish"] = "sv", ["norwegian"] = "no",
        ["greek"] = "el", ["hebrew"] = "he", ["hindi"] = "hi", ["persian"] = "fa", ["romanian"] = "ro",
        ["catalan"] = "ca", ["esperanto"] = "eo", ["estonian"] = "et", ["javanese"] = "jv", ["cebuano"] = "ceb",
    };

    // Everything comes from the gallery's JS data on the CDN
    protected override bool RequiresNavigation => false;

    public HitomiParser(WebDriver driver, Dictionary<string, string> requestHeaders,
                        FilenameScheme filenameScheme = FilenameScheme.Original) : base(driver, requestHeaders,
        IHtmlParser.GetFilenameScheme<HitomiParser>(filenameScheme))
    {
    }

    /// <summary>
    ///     Gets a gallery's pages from hitomi's gallery data and builds their webp URLs with the current routing
    ///     table, laid out like nhentai rips: numbered pages plus a ComicInfo.xml, ready to zip into a cbz.
    /// </summary>
    /// <returns>A RipInfo object containing the image links and the directory name</returns>
    public override async Task<RipInfo> Parse(CancellationToken cancellationToken = default)
    {
        var galleryId = HitomiClient.GetGalleryId(GivenUrl) ??
                        throw new RipperException($"Unable to find a gallery id in {GivenUrl}");
        var userAgent = UserAgentRuleRegistry.Resolve(GivenUrl, Config.UserAgent);
        using var client = new HitomiClient(HttpClient, userAgent);

        HitomiGallery gallery;
        HitomiGg gg;
        string cdnDomain;
        try
        {
            gallery = await client.GetGalleryAsync(galleryId, cancellationToken);
            gg = await client.GetGgAsync(cancellationToken);
            cdnDomain = await client.GetCdnDomainAsync(cancellationToken);
        }
        catch (HttpRequestException e)
        {
            throw new RipperException($"Unable to get hitomi gallery {galleryId}: {e.Message}", e);
        }

        var imageUrls = GetImageUrls(gallery, cdnDomain, gg);
        Logger.Debug("Gallery {GalleryId} has {Count} pages", galleryId, imageUrls.Count);

        var links = imageUrls.Select((url, i) => FileLink.WithFilename(url,
                                 GetPageFilename(i, imageUrls.Count, url), FilenameScheme.Original))
                             .ToList();
        links.Add(FileLink.WithFilename(ToDataUrl(BuildComicInfo(gallery)), ComicInfoFilename,
            FilenameScheme.Original, linkInfo: LinkInfo.Base64));

        return await RipInfo.FromUrlListAsync(links.ToStringFileLinkWrapperList(), GetTitle(gallery),
            FilenameScheme.Original);
    }

    public static List<string> GetImageUrls(HitomiGallery gallery, string cdnDomain, HitomiGg gg) =>
        gallery.Files
               .Where(file => !string.IsNullOrEmpty(file.Hash))
               .Select(file => HitomiClient.GetImageUrl(cdnDomain, gg, file.Hash, HitomiImageFormat.Webp))
               .ToList();

    private static string GetTitle(HitomiGallery gallery) =>
        string.IsNullOrWhiteSpace(gallery.Title) ? gallery.Id.ToString() : gallery.Title;

    /// <summary>A page's 1-based position zero-padded to at least 3 digits, plus the extension from its URL.</summary>
    public static string GetPageFilename(int index, int pageCount, string url)
    {
        var width = Math.Max(MinPageNumberDigits, pageCount.ToString().Length);
        return (index + 1).ToString().PadLeft(width, '0') + Path.GetExtension(new Uri(url).AbsolutePath);
    }

    /// <summary>A ComicRack-schema <c>ComicInfo.xml</c> holding the gallery's metadata.</summary>
    public static string BuildComicInfo(HitomiGallery gallery)
    {
        static string? Join(IEnumerable<string>? names)
        {
            var list = names?.Where(name => !string.IsNullOrWhiteSpace(name)).Distinct().ToList();
            return list is null || list.Count == 0 ? null : string.Join(", ", list);
        }

        var uploaded = gallery.UploadDate;
        var artists = Join(gallery.Artists?.Select(a => a.Name));
        var title = GetTitle(gallery);
        var language = gallery.Language is null ? null : LanguageCodes.GetValueOrDefault(gallery.Language);
        var pages = gallery.Files.Where(file => !string.IsNullOrEmpty(file.Hash)).ToList();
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
            Element("Genre", gallery.Type),
            Element("Tags", Join(gallery.Tags?.Select(tag => tag.ToString()))),
            Element("Web", gallery.Url),
            Element("PageCount", pages.Count),
            Element("LanguageISO", language),
            Element("Manga", gallery.Type is "doujinshi" or "manga" ? "YesAndRightToLeft" : null),
            Element("Characters", Join(gallery.Characters?.Select(c => c.Name))),
            Element("Teams", Join(gallery.Groups?.Select(g => g.Name))),
            Element("SeriesGroup", Join(gallery.Parodies?.Select(p => p.Name))),
            Element("AgeRating", "Adults Only 18+"),
            BuildPages(pages),
            Element("LocalizedSeries", gallery.JapaneseTitle));
        return new XDeclaration("1.0", "utf-8", null) + Environment.NewLine + root;
    }

    private static XElement? BuildPages(List<HitomiFile> pages) =>
        pages.Count == 0
            ? null
            : new XElement("Pages", pages.Select((page, i) => new XElement("Page",
                new XAttribute("Image", i),
                i == 0 ? new XAttribute("Type", "FrontCover") : null,
                page.Width > 0 ? new XAttribute("ImageWidth", page.Width) : null,
                page.Height > 0 ? new XAttribute("ImageHeight", page.Height) : null)));

    private static XElement? Element(string name, object? value) =>
        value is null || (value is string text && string.IsNullOrWhiteSpace(text)) ? null : new XElement(name, value);

    private static string ToDataUrl(string xml) =>
        $"data:application/xml;base64,{Convert.ToBase64String(Encoding.UTF8.GetBytes(xml))}";
}
