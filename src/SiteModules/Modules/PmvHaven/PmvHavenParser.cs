using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.Exceptions;
using NicheImageRipper.Sdk.SiteParsing;
using NicheImageRipper.SiteModules.Modules.PmvHaven.Models;
using WebDriver = NicheImageRipper.Sdk.Driver.WebDriver;

namespace NicheImageRipper.SiteModules.Modules.PmvHaven;

public class PmvHavenParser : HtmlParser, IHtmlParser, IUpdatableHtmlParser
{
    public static string ParserName => "pmvhaven";
    public static string[] SupportedUrls => ["https://pmvhaven.com/"];
    protected override bool RequiresNavigation => false;

    // Videos are only added, so an update only fetches the details of videos not ripped yet. A full diff fetches
    // them all again, to also catch removed or reordered videos.
    public static GalleryUpdateStrategy DefaultUpdateStrategy => GalleryUpdateStrategy.NewItemsOnly;

    public static GalleryUpdateStrategy[] SupportedUpdateStrategies =>
        [GalleryUpdateStrategy.NewItemsOnly, GalleryUpdateStrategy.FullDiff];

    // Profiles list videos newest first; playlists add videos at the end
    public NewItemPlacement NewItemPlacement => GivenUrl.Contains("/profile/") ? NewItemPlacement.Start : NewItemPlacement.End;
    public GalleryUpdateContext? UpdateContext { get; set; }

    /// <summary>Item keys of the links the last <see cref="Parse"/> returned, by URL.</summary>
    private readonly Dictionary<string, string> _itemKeys = [];

    public PmvHavenParser(WebDriver driver,
                          Dictionary<string, string> requestHeaders,
                          FilenameScheme filenameScheme = FilenameScheme.Original) : base(driver,
        requestHeaders, IHtmlParser.GetFilenameScheme<PmvHavenParser>(filenameScheme))
    {
    }

    /// <summary>
    ///     Queries the pmvhaven.com API and extracts the relevant information necessary for downloading videos from the site
    /// </summary>
    /// <returns>A RipInfo object containing the video links and the directory name</returns>
    public override async Task<RipInfo> Parse(CancellationToken cancellationToken = default)
    {
        var client = new PmvHavenClient(HttpClient);
        var segments = new Uri(GivenUrl).AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 2)
        {
            throw new FeatureNotSupportedException(GivenUrl, "Only videos, playlists and profiles are supported.");
        }

        _itemKeys.Clear();
        string dirName;
        List<StringFileLinkWrapper> videos = [];
        switch (segments[0])
        {
            case "video":
            {
                // Slug is "<title>-<words>_<id>"
                var id = segments[1].Split('_')[^1];
                var video = await client.GetVideoInfo(id, cancellationToken);
                dirName = video.Title;
                videos.Add(CreateLink(video.Id, video.Title, video.HlsMasterPlaylistUrl, video.VideoUrl));
                break;
            }
            case "playlists":
            {
                var playlistId = segments[1];
                var playlist = await client.GetPlaylist(playlistId, cancellationToken: cancellationToken);
                dirName = playlist.Data?.Name ?? playlistId;
                await foreach (var video in client.GetPlaylistVideos(playlistId, cancellationToken))
                {
                    videos.Add(CreateLink(video.Id, video.Title, video.HlsMasterPlaylistUrl, video.VideoUrl));
                }

                break;
            }
            case "profile":
            {
                var userId = segments[1];
                var user = await client.GetUser(userId, cancellationToken);
                dirName = user.Username;
                List<PmvHavenVideo> listings = [];
                await foreach (var video in client.GetAllUserVideos(userId, cancellationToken))
                {
                    listings.Add(video);
                }

                Logger.Information("Found {count} videos in profile.", listings.Count);
                var newOnly = UpdateContext?.Strategy == GalleryUpdateStrategy.NewItemsOnly;
                foreach (var listing in listings)
                {
                    if (newOnly && UpdateContext!.IsKnown(GetItemKey(listing.Id)))
                    {
                        Logger.Debug("Skipping video {Id}, ripped before", listing.Id);
                        continue;
                    }

                    // Listings don't include the HLS playlist, so fetch each video's details
                    var video = await client.GetVideoInfo(listing.Id, cancellationToken);
                    videos.Add(CreateLink(video.Id, video.Title, video.HlsMasterPlaylistUrl, video.VideoUrl));
                }

                break;
            }
            default:
                throw new FeatureNotSupportedException(GivenUrl,
                    "Only videos, playlists and profiles are supported.");
        }

        return await RipInfo.FromUrlListAsync(videos, dirName, FilenameScheme);
    }

    /// <summary>
    ///     Prefers the HLS playlist, since the original upload isn't always publicly readable
    /// </summary>
    private FileLink CreateLink(string id, string title, string? hlsMasterPlaylistUrl, string videoUrl)
    {
        var filename = $"{title}_{id}.mp4";
        FileLink link;
        if (!string.IsNullOrEmpty(hlsMasterPlaylistUrl))
        {
            link = FileLink.WithFilename(hlsMasterPlaylistUrl, filename, FilenameScheme,
                linkInfo: LinkInfo.M3U8Ffmpeg, filenameCleaning: FilenameCleaning.Full);
        }
        else if (string.IsNullOrEmpty(videoUrl))
        {
            throw new RipperException($"PmvHaven video {id} has no downloadable URL.");
        }
        else
        {
            link = FileLink.WithFilename(videoUrl, filename, FilenameScheme, filenameCleaning: FilenameCleaning.Full);
        }

        // A URL seen before keeps its first key, as RipInfo only keeps the first of repeated URLs
        _itemKeys.TryAdd(link.Url, GetItemKey(id));
        return link;
    }

    /// <summary>Videos are keyed by id, as their stream URLs aren't guaranteed to stay the same.</summary>
    public string GetItemKey(FileLink link) => _itemKeys.GetValueOrDefault(link.Url, link.Url);

    private static string GetItemKey(string videoId) => $"video:{videoId}";
}