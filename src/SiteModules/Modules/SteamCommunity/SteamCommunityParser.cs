using Microsoft.Extensions.Primitives;
using NicheImageRipper.Sdk.Common.ExtensionMethods;
using NicheImageRipper.Sdk.Configuration;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.Exceptions;
using NicheImageRipper.Sdk.Features;
using NicheImageRipper.Sdk.SiteParsing;
using NicheImageRipper.Sdk.Utility;
using SteamKit2.Internal;
using SteamApiClientType = SteamApiClient.SteamApiClient;
using SteamApiClientOptions = SteamApiClient.SteamApiClientOptions;
using SteamApiException = SteamApiClient.SteamApiException;
using JsonFileSteamTokenStore = SteamApiClient.JsonFileSteamTokenStore;
using WebDriver = NicheImageRipper.Sdk.Driver.WebDriver;

namespace NicheImageRipper.SiteModules.Modules.SteamCommunity;

public class SteamCommunityParser : HtmlParser, IHtmlParser, INormalizingHtmlParser, IUpdatableHtmlParser
{
    public static string ParserName => "steamcommunity";
    public static string[] SupportedUrls => ["https://steamcommunity.com/"];
    public static IReadOnlyList<(string Pattern, UrlMatchKind Kind)> NormalizationPatterns { get; } =
        [("steamcommunity.com", UrlMatchKind.Contains)];

    // New workshop items are usually what matters, so only those are downloaded by default. A full diff also
    // downloads items whose author updated them since (see GetItemVersion).
    // Links are https://steamcommunity.com/<appId>|<fileId>, which are stable, so they are the item keys.
    public static GalleryUpdateStrategy DefaultUpdateStrategy => GalleryUpdateStrategy.NewItemsOnly;

    public static GalleryUpdateStrategy[] SupportedUpdateStrategies =>
        [GalleryUpdateStrategy.NewItemsOnly, GalleryUpdateStrategy.FullDiff];

    // A user's items are listed most recently updated first; a collection's in its own order
    public NewItemPlacement NewItemPlacement => _isUserListing ? NewItemPlacement.Start : NewItemPlacement.End;
    public GalleryUpdateContext? UpdateContext { get; set; }

    private bool _isUserListing;

    /// <summary>Each item's last update time, by link URL.</summary>
    private readonly Dictionary<string, string> _itemVersions = [];

    /// <summary>The item's last update time, so a full diff downloads it again when its author updates it.</summary>
    public string? GetItemVersion(FileLink link) => _itemVersions.GetValueOrDefault(link.Url);

    // Lazy so the token path is resolved after the host has set AppData.Directory
    private static readonly Lazy<SteamApiClientType> LazySteamApiClient = new(() => new SteamApiClientType(
        new SteamApiClientOptions
        {
            Authenticator = new SteamGuardPromptAuthenticator(),
            TokenStore = new JsonFileSteamTokenStore(AppData.GetPath("steamConfig.json")),
        }));

    internal static SteamApiClientType SteamApiClient => LazySteamApiClient.Value;

    /// <summary>
    ///     Logs on, turning failures that retrying can't fix (throttled, wrong password, no Steam Guard code) into a
    ///     non-retryable error, so the rip stops instead of hammering Steam into a longer block.
    /// </summary>
    internal static async Task LoginAsync(string username, string password, CancellationToken cancellationToken)
    {
        try
        {
            await SteamApiClient.LoginAsync(username, password, cancellationToken);
        }
        catch (SteamApiException e) when (e.IsPermanentLogonFailure)
        {
            throw new RipperCredentialException(e.Message, e) { Retryable = false };
        }
    }

    public SteamCommunityParser(WebDriver driver,
                                Dictionary<string, string> requestHeaders,
                                FilenameScheme filenameScheme = FilenameScheme.Original) : base(driver, requestHeaders,
        IHtmlParser.GetFilenameScheme<SteamCommunityParser>(filenameScheme))
    {
    }

    /// <summary>
    ///     Parses  the HTML for steamcommunity.com and extracts the relevant information necessary for downloading images from the site
    /// </summary>
    /// <returns>A RipInfo object containing the image links and the directory name</returns>
    public override async Task<RipInfo> Parse(CancellationToken cancellationToken = default)
    {
        var available = AvailableFeatureManager.AvailableFeatures.HasFeature(FeatureKeys.SteamCmd,
            () => ProcessRunner.CheckForProcess("steamcmd", "+login anonymous +quit"));
        if (!available)
        {
            throw new FeatureNotAvailableException(FeatureKeys.SteamCmd);
        }
        
        var credentials = Config.GetSiteConfig(ParserName)?.Login;
        var (username, password) = credentials.Deconstruct();
        if (username.IsNullOrEmpty())
        {
            throw new RipperException(
                "No username found for steamcommunity.com, cannot parse. Please provide a username in the config file.");
        }

        await LoginAsync(username, password ?? "", cancellationToken);
        _itemVersions.Clear();
        _isUserListing = !CurrentUrl.Contains("/filedetails");
        if (!_isUserListing)
        {
            return await ParseWorkshopItem(cancellationToken);
        }

        ulong steamId;
        string dirName;
        if (CurrentUrl.Contains("/profiles/"))
        {
            var idString = CurrentUrl.Split("/")[4];
            steamId = ulong.Parse(idString);
            dirName = await SteamApiClient.GetPersonaNameAsync(steamId, cancellationToken);
        }
        else if (CurrentUrl.Contains("/id/"))
        {
            var vanityName = CurrentUrl.Split("/")[4];
            steamId = await SteamApiClientType.ResolveVanityUrlAsync(vanityName, cancellationToken);
            dirName = vanityName;
        }
        else
        {
            throw new RipperException($"Unknown url format provided: {CurrentUrl}");
        }

        var query = UrlUtility.ParseUrlQueryParameters(CurrentUrl);
        // ReSharper disable once InlineOutVariableDeclaration
        StringValues appIdString;
        if (query is null || !query.TryGetValue("appid", out appIdString))
        {
            appIdString =
                "431960"; // This is mainly for getting Wallpaper Engine items, other types are not really supported atm
        }

        var appId = uint.Parse(appIdString!);
        var files = await SteamApiClient.GetUserWorkshopItemsAsync(steamId, appId, cancellationToken);
        return await CreateRipInfo(files, dirName);
    }

    /// <summary>
    ///     Parses a single workshop item or a collection (sharedfiles/filedetails/?id=...). Unlike profile pages,
    ///     these are accessible even when the creator's profile is private, as long as the items themselves are
    ///     public or unlisted.
    /// </summary>
    private async Task<RipInfo> ParseWorkshopItem(CancellationToken cancellationToken)
    {
        var query = UrlUtility.ParseUrlQueryParameters(CurrentUrl);
        if (query is null || !query.TryGetValue("id", out var idString) || !ulong.TryParse(idString, out var fileId))
        {
            throw new RipperException($"No workshop item id found in url: {CurrentUrl}");
        }

        var (root, items) = await SteamApiClient.ResolveWorkshopItemAsync(fileId, cancellationToken);
        var dirName = string.IsNullOrWhiteSpace(root.title) ? fileId.ToString() : root.title;
        return await CreateRipInfo(items, dirName);
    }

    private async Task<RipInfo> CreateRipInfo(IEnumerable<PublishedFileDetails> files, string dirName)
    {
        var images = files.Select(file =>
                           {
                               var url = FormatSteamWorkshopDownloadUrl(file.consumer_appid.ToString(),
                                   file.publishedfileid.ToString());
                               if (file.time_updated != 0)
                               {
                                   _itemVersions.TryAdd(url, file.time_updated.ToString());
                               }

                               return url;
                           })
                          .Select(url =>
                               FileLink.WithDownloadResolvedFilename(url, FilenameScheme,
                                   linkInfo: SteamCommunityLinkInfo.SteamCommunity))
                          .Select(imageLink => (StringFileLinkWrapper)imageLink).ToList();
        return await RipInfo.FromUrlListAsync(images, dirName, FilenameScheme);
    }

    private static string FormatSteamWorkshopDownloadUrl(string appId, string fileId)
    {
        // The URL doesn't matter, the extractor will use the appId and fileId to download the file using steamcmd.
        // This is mainly a hack to get around URL validation in ImageLink
        return $"https://steamcommunity.com/{appId}|{fileId}";
    }
    
    public static string NormalizeUrl(string url)
    {
        var parts = url.Split('?');
        var parameters = parts.Length > 1 ? parts[1].Split('&') : [];
        if (parameters.Length < 1)
        {
            throw new RipperException("Unexpected Steam Community URL format: " + url);
        }

        if (parts[0].Contains("/filedetails"))
        {
            var id = parameters.FirstOrDefault(p => p.StartsWith("id="));
            if (id is null)
            {
                throw new RipperException("Unexpected Steam Community URL format: " + url);
            }

            return $"https://steamcommunity.com/sharedfiles/filedetails/?{id}";
        }

        var appId = parameters.FirstOrDefault(p => p.StartsWith("appid"));
        if (appId is null)
        {
            throw new RipperException("Unexpected Steam Community URL format: " + url);
        }

        var normalizedUrl = $"{parts[0]}?{appId}";
        return normalizedUrl;
    }
}