using NicheImageRipper.Sdk.Common.ExtensionMethods;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.Exceptions;
using NicheImageRipper.Sdk.SiteParsing;
using OpenQA.Selenium;
using PatreonApiClient;
using PatreonApiClient.Models;
using WebDriver = NicheImageRipper.Sdk.Driver.WebDriver;

namespace NicheImageRipper.SiteModules.Modules.Patreon;

public class PatreonParser : HtmlParser, IHtmlParser, IUpdatableHtmlParser
{
    public static string ParserName => "patreon";
    public static string[] SupportedUrls { get; } = ["https://www.patreon.com/"];

    // Posts are only added, so by default only pages with new posts are fetched. A full diff refetches every post to
    // also catch older posts that became visible (e.g. a higher tier) or had media added
    public static GalleryUpdateStrategy DefaultUpdateStrategy => GalleryUpdateStrategy.NewItemsOnly;

    public static GalleryUpdateStrategy[] SupportedUpdateStrategies =>
        [GalleryUpdateStrategy.NewItemsOnly, GalleryUpdateStrategy.FullDiff];

    // The API lists posts newest first
    public NewItemPlacement NewItemPlacement => NewItemPlacement.Start;
    public GalleryUpdateContext? UpdateContext { get; set; }

    /// <summary>Item keys of the links the last parse returned, by URL.</summary>
    private readonly Dictionary<string, string> _itemKeys = [];

    /// <summary>Files are keyed by media id (<c>media:{id}</c>), as their URLs are signed and expire.</summary>
    public string GetItemKey(FileLink link) => _itemKeys.GetValueOrDefault(link.Url, link.Url);

    public PatreonParser(WebDriver driver, Dictionary<string, string> requestHeaders,
                         FilenameScheme filenameScheme = FilenameScheme.Original) : base(driver, requestHeaders,
        IHtmlParser.GetFilenameScheme<PatreonParser>(filenameScheme))
    {
    }

    /// <summary>
    ///     Parses the html for patreon.com and extracts the relevant information necessary for downloading images from the site
    /// </summary>
    /// <returns>A RipInfo object containing the image links and the directory name</returns>
    public override async Task<RipInfo> Parse(CancellationToken cancellationToken = default)
    {
        var sessionIds = Config.GetSiteConfig(ParserName)?.Cookies ?? [];
        if (sessionIds.Length == 0)
        {
            throw new RipperException("No session found for " + ParserName);
        }

        _itemKeys.Clear();
        var newOnly = UpdateContext?.Strategy == GalleryUpdateStrategy.NewItemsOnly;
        var dirName = CurrentUrl.Split('/')[^1].Split('?')[0];
        var images = new List<StringFileLinkWrapper>();
        var seen = new HashSet<string>();
        using var client = new PatreonClient(sessionIds[0]);

        await foreach (var (i, page) in client.GetPosts(CurrentUrl, cancellationToken)
                                              .EnumerateAsync(cancellationToken: cancellationToken))
        {
            if (i == 0)
            {
                dirName = page.Included.Where(included => included.Type == "campaign")
                              .Select(included => included.GetAttributes<CampaignAttributes>()?.Name)
                              .FirstOrDefault() ?? dirName;
            }

            var pageFiles = 0;
            var pageKnown = 0;
            foreach (var file in page.GetFiles())
            {
                if (!seen.Add(file.MediaId))
                {
                    continue; // dedupe on media id, not URL
                }

                var key = GetItemKey(file.MediaId);
                pageFiles++;
                if (UpdateContext?.IsKnown(key) == true)
                {
                    pageKnown++;
                }

                var link = FileLink.WithFilename(file.Url, file.FileName, FilenameScheme);
                _itemKeys.TryAdd(link.Url, key);
                images.Add(link);
            }

            // Posts are newest first, so once a whole page's files were ripped before, the rest were too. A page with
            // some new files doesn't stop, in case posts were published out of order
            if (newOnly && pageFiles > 0 && pageKnown == pageFiles)
            {
                Logger.Information("Reached posts ripped before; stopping");
                break;
            }
        }

        return await RipInfo.FromUrlListAsync(images, dirName, FilenameScheme);
    }

    public static string GetItemKey(string mediaId) => $"media:{mediaId}";
}