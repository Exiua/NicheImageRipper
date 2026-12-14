using IwaraApiClient;
using NicheImageRipper.Sdk.Common.ExtensionMethods;
using NicheImageRipper.Sdk.Configuration;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.Exceptions;
using NicheImageRipper.Sdk.SiteParsing;
using WebDriver = NicheImageRipper.Sdk.Driver.WebDriver;

namespace NicheImageRipper.SiteModules.Modules.Iwara;

public class IwaraParser : HtmlParser, IHtmlParser, IUpdatableHtmlParser
{
    public static string ParserName => "iwara";
    public static string[] SupportedUrls => ["https://www.iwara.tv/"];

    private const string ImageKeyPrefix = "image:";

    // Videos and images are only added, so stopping at the ones ripped before is the default. A full diff fetches
    // every video and image to also catch deleted ones and images with files added
    public static GalleryUpdateStrategy DefaultUpdateStrategy => GalleryUpdateStrategy.NewItemsOnly;

    public static GalleryUpdateStrategy[] SupportedUpdateStrategies =>
        [GalleryUpdateStrategy.NewItemsOnly, GalleryUpdateStrategy.FullDiff];

    // Videos and images are both listed newest first
    public NewItemPlacement NewItemPlacement => NewItemPlacement.Start;
    public GalleryUpdateContext? UpdateContext { get; set; }

    /// <summary>Item keys of the image files the last parse returned, by URL.</summary>
    private readonly Dictionary<string, string> _itemKeys = [];

    /// <summary>
    ///     Image files are keyed by their image post and position (<c>image:{imageId}/{index}</c>), so an update rip
    ///     can skip looking up image posts it already ripped. Videos are keyed by their URL, which is permanent
    ///     (<c>https://api.iwara.tv/video/{id}</c>, or the embed URL).
    /// </summary>
    public string GetItemKey(FileLink link) => _itemKeys.GetValueOrDefault(link.Url, link.Url);

    internal static IwaraClient Client { get; } = CreateClient();

    public IwaraParser(WebDriver driver, Dictionary<string, string> requestHeaders,
                       FilenameScheme filenameScheme = FilenameScheme.Original) : base(driver,
        requestHeaders, IHtmlParser.GetFilenameScheme<IwaraParser>(filenameScheme))
    {
    }

    /// <summary>
    ///     Parses the html for site and extracts the relevant information necessary for downloading images from the site
    /// </summary>
    /// <returns>A RipInfo object containing the image links and the directory name</returns>
    public override async Task<RipInfo> Parse(CancellationToken cancellationToken = default)
    {
        var client = Client;
        string dirName;
        var files = new List<StringFileLinkWrapper>();
        if (CurrentUrl.Contains("/video/"))
        {
            throw new NotImplementedException();
        }
        else if (CurrentUrl.Contains("/profile/"))
        {
            var userId = CurrentUrl.Split('/')[4].Split("?")[0];
            var userResponse = await client.GetUser(userId, cancellationToken);
            if (userResponse is null)
            {
                throw new RipperException($"User not found: {userId}");
            }

            dirName = $"{userResponse.User.Name} ({userId})";
            var user = userResponse.User;
            _itemKeys.Clear();
            // On a NewItemsOnly update, paging stops after the first page with something ripped before, as both
            // lists are newest first and everything after it is older
            var context = UpdateContext?.Strategy == GalleryUpdateStrategy.NewItemsOnly ? UpdateContext : null;
            var knownImages = GetKnownImages(context);
            var page = 0;
            while (true)
            {
                var videos = await client.GetUserVideos(user.Id, page, cancellationToken: cancellationToken);
                if (videos is null)
                {
                    Logger.Warning("Videos not found for user {UserId}", userId);
                    break;
                }

                var reachedKnown = false;
                foreach (var video in videos.Results)
                {
                    // TODO: Query each video and extract urls from the Body prop and see if we can parse that
                    if (video.EmbedUrl is not null)
                    {
                        files.Add(video.EmbedUrl);
                    }
                    else
                    {
                        var videoLink = $"https://api.iwara.tv/video/{video.Id}";
                        var fileLink = FileLink.WithFilename(videoLink, $"{video.Title}.mp4", FilenameScheme,
                            linkInfo: IwaraLinkInfo.Iwara, filenameCleaning: FilenameCleaning.Full);
                        files.Add(fileLink);
                        reachedKnown |= context?.IsKnown(fileLink.Url) == true;
                    }
                }

                // When retrieved fewer items than limit
                if (videos.Results.Count < videos.Limit)
                {
                    break;
                }

                if (reachedKnown)
                {
                    Logger.Information("Reached videos ripped before; not loading more pages");
                    break;
                }

                page++;
            }

            page = 0;
            while (true)
            {
                var imagesResponse = await client.GetUserImages(user.Id, page, cancellationToken: cancellationToken);
                if (imagesResponse is null)
                {
                    Logger.Warning("Images not found for user {UserId}", userId);
                    break;
                }

                var reachedKnown = false;
                foreach (var image in imagesResponse.Results)
                {
                    if (knownImages.Contains(image.Id))
                    {
                        reachedKnown = true;
                        continue;
                    }

                    var imageResponse = await client.GetImage(image.Id, cancellationToken);
                    if (imageResponse is null)
                    {
                        Logger.Error("Image not found for image ID {ImageId}", image.Id);
                        throw new RipperException($"Image not found for image ID {image.Id}");
                    }

                    var imgs = imageResponse.Files;
                    if (imgs.Count == 0)
                    {
                        Logger.Error("No images found for image ID {ImageId}", image.Id);
                        throw new RipperException($"No images found for image ID {image.Id}");
                    }

                    foreach (var (i, img) in imgs.Enumerate())
                    {
                        var imageUrl = $"https://i.iwara.tv/image/original/{img.Id}/{img.Name}";
                        files.Add(imageUrl);
                        // Keyed by FileLink.Url, which RipInfo normalizes from the raw URL. A URL seen before keeps
                        // its first key, as RipInfo only keeps the first of repeated URLs
                        _itemKeys.TryAdd(FileLink.WithDownloadResolvedFilename(imageUrl, FilenameScheme).Url,
                            $"{ImageKeyPrefix}{image.Id}/{i}");
                    }
                }

                // When fewer items than limit were returned
                if (imagesResponse.Count < imagesResponse.Limit)
                {
                    break;
                }

                if (reachedKnown)
                {
                    Logger.Information("Reached images ripped before; not loading more pages");
                    break;
                }

                page++;
            }
        }
        else
        {
            throw new FeatureNotSupportedException("IwaraParser", $"Unsupported URL format: {CurrentUrl}");
        }

        return await RipInfo.FromUrlListAsync(files, dirName, FilenameScheme);
    }

    /// <summary>Image posts with files among the items already ripped; empty without a context.</summary>
    private static HashSet<string> GetKnownImages(GalleryUpdateContext? context)
    {
        var images = new HashSet<string>();
        if (context is null)
        {
            return images;
        }

        foreach (var key in context.KnownItemKeys)
        {
            var indexSeparator = key.LastIndexOf('/');
            if (key.StartsWith(ImageKeyPrefix, StringComparison.Ordinal) && indexSeparator > ImageKeyPrefix.Length)
            {
                images.Add(key[ImageKeyPrefix.Length..indexSeparator]);
            }
        }

        return images;
    }

    private static IwaraClient CreateClient()
    {
        var credentials = Config.GetSiteConfig(ParserName)?.Login;
        var (username, password) = credentials.Deconstruct();
        if (username.IsNullOrEmpty() || password.IsNullOrEmpty())
        {
            throw new RipperCredentialException(
                $"No login credentials found for {ParserName}. Please provide a username and password in the configuration.");
        }

        return new IwaraClient(username, password);
    }
}