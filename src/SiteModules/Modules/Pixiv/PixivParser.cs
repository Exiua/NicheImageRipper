using System.Text.RegularExpressions;
using NicheImageRipper.Sdk.Common.ExtensionMethods;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.SiteParsing;
using PixivApi;
using PixivApi.Utilities;

using WebDriver = NicheImageRipper.Sdk.Driver.WebDriver;

namespace NicheImageRipper.SiteModules.Modules.Pixiv;

public partial class PixivParser : HtmlParser, IHtmlParser, IUpdatableHtmlParser
{
    public static string ParserName => "pixiv";
    public static string[] SupportedUrls => ["https://www.pixiv.net/"];

    // Illusts are only added, so by default paging stops once it reaches illusts ripped before. A full diff lists
    // every illust to also catch pages added to an existing illust
    public static GalleryUpdateStrategy DefaultUpdateStrategy => GalleryUpdateStrategy.NewItemsOnly;

    public static GalleryUpdateStrategy[] SupportedUpdateStrategies =>
        [GalleryUpdateStrategy.NewItemsOnly, GalleryUpdateStrategy.FullDiff];

    // The API lists illusts newest first
    public NewItemPlacement NewItemPlacement => NewItemPlacement.Start;
    public GalleryUpdateContext? UpdateContext { get; set; }

    /// <summary>
    ///     Original images are keyed by illust id and page (<c>illust:{id}/{page}</c>), as their URL path holds the
    ///     upload time, which changes when the artist edits the illust. Other links (ugoira, external) are their URL.
    /// </summary>
    public string GetItemKey(FileLink link) => GetItemKey(link.Url);

    private static string GetItemKey(string url) =>
        OriginalImageRegex().Match(url) is { Success: true } match
            ? $"illust:{match.Groups[1].Value}/{match.Groups[2].Value}"
            : url;

    private PixivApiClient PixivClient { get; set; } = new();

    public PixivParser(WebDriver driver,  Dictionary<string, string> requestHeaders,
                       FilenameScheme filenameScheme = FilenameScheme.Original) : base(driver, 
        requestHeaders, IHtmlParser.GetFilenameScheme<PixivParser>(filenameScheme))
    {
    }

    /// <summary>
    ///     Parses the HTML for pixiv.net and extracts the relevant information necessary for downloading images from the site
    /// </summary>
    /// <returns>A RipInfo object containing the image links and the directory name</returns>
    public override async Task<RipInfo> Parse(CancellationToken cancellationToken = default)
    {
        const int delay = 500;
        const int illustsPerPage = 30;
        var siteConfig = Config.GetSiteConfig(ParserName);
        var cookies = siteConfig?.Cookies ?? [];
        if (cookies.Length == 0)
        {
            Logger.Error("Pixiv session ID is not set. Please add your Pixiv PHPSESSID token to the config file.");
            return RipInfo.Empty;
        }

        var refreshToken = siteConfig?.Key ?? "";
        if (refreshToken == "")
        {
            Logger.Error("Pixiv refresh token is not set. Please add your Pixiv refresh token to the config file.");
            return RipInfo.Empty;
        }

        var client = PixivClient;
        _ = await client.Auth(refreshToken, cancellationToken: cancellationToken);
        var artistId = CurrentUrl.Split("/")[5];
        var userIllusts = await client.UserIllusts(artistId, cancellationToken: cancellationToken);
        var dirName = $"[Pixiv] {userIllusts.User.Name} ({artistId})";
        var images = new List<StringFileLinkWrapper>();
        var newOnly = UpdateContext?.Strategy == GalleryUpdateStrategy.NewItemsOnly;
        var page = 0;
        while (true)
        {
            page++;
            Logger.Information("Parsing page {Page}", page);
            var pageIllusts = 0;
            var pageKnown = 0;
            foreach (var illust in userIllusts.Illusts)
            {
                var firstImage = images.Count;
                switch (illust.Type)
                {
                    case "illust":
                    {
                        if (illust.PageCount == 1)
                        {
                            var url = illust.MetaSinglePage.OriginalImageUrl!;
                            images.Add(url);
                        }
                        else
                        {
                            for (var i = 0; i < illust.PageCount; i++)
                            {
                                var url = illust.MetaPages[i].ImageUrls.Large.ToOriginalUrl();
                                images.Add(url);
                            }
                        }

                        break;
                    }

                    case "ugoira":
                    {
                        var illustId = illust.Id;
                        var filename = $"{illustId}.webp";
                        var url = $"https://www.pixiv.net/artworks/{illustId}";
                        var img = FileLink.WithFilename(url, filename, FilenameScheme,
                            linkInfo: PixivUgoiraLinkInfo.PixivUgoira);
                        images.Add(img);
                        break;
                    }

                    default:
                        Logger.Warning("Unknown/unsupported illustration type: {Type}", illust.Type);
                        break;
                }

                if (images.Count > firstImage)
                {
                    pageIllusts++;
                    if (UpdateContext?.IsKnown(GetItemKey(images[firstImage].ToString())) == true)
                    {
                        pageKnown++;
                    }
                }

                var description = illust.Caption;
                if (!string.IsNullOrWhiteSpace(description))
                {
                    var descHtml = $"<div>{description}</div>";
                    var soup = await Soupify(descHtml, urlString: false, cancellationToken: cancellationToken);
                    var links = soup.SelectNodesSafe("./a").Select(a => a.GetHref())
                                    .Select(href => href.Remove("/jump.php?")).Select(Uri.UnescapeDataString)
                                    .Where(ExternalLinkExtractor.UrlCanBeParsed).ToStringFileLinks();
                    images.AddRange(links);
                }
            }

            if (userIllusts.Illusts.Count < illustsPerPage)
            {
                break;
            }

            // Illusts are newest first, so once a whole page was ripped before, the rest were too. A page with some
            // new illusts doesn't stop, in case illusts were published out of order
            if (newOnly && pageIllusts > 0 && pageKnown == pageIllusts)
            {
                Logger.Information("Reached illusts ripped before; stopping");
                break;
            }

            userIllusts = await client.UserIllusts(artistId, offset: page * illustsPerPage,
                cancellationToken: cancellationToken);
            await Sleep(delay, cancellationToken);
        }

        return await RipInfo.FromUrlListAsync(images, dirName, FilenameScheme);
    }

    [GeneratedRegex(@"/img-original/img/.+/(\d+)_p(\d+)\.\w+$")]
    private static partial Regex OriginalImageRegex();
}