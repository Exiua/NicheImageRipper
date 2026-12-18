using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using NicheImageRipper.Sdk.Common.ExtensionMethods;
using NicheImageRipper.Sdk.Configuration;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.Exceptions;
using NicheImageRipper.Sdk.Features;
using NicheImageRipper.Sdk.SiteParsing;
using NicheImageRipper.Sdk.Utility;
using WebDriver = NicheImageRipper.Sdk.Driver.WebDriver;

namespace NicheImageRipper.SiteModules.Modules.Youtube;

public class YoutubeParser : HtmlParser, IHtmlParser, INormalizingHtmlParser, IUpdatableHtmlParser,
                             ICustomSettingsHtmlParser, IInteractiveLoginHtmlParser
{
    public static string ParserName => "youtube";
    public static ISiteLoginHandler LoginHandler { get; } = new YoutubeCookiesLoginHandler();
    public static string[] SupportedUrls => ["https://www.youtube.com/"];
    public static Type CustomSettingsType => typeof(YoutubeSettings);
    protected override bool RequiresNavigation => false;
    public static IReadOnlyList<(string Pattern, UrlMatchKind Kind)> NormalizationPatterns { get; } =
        [("youtube.com", UrlMatchKind.Contains), ("youtu.be", UrlMatchKind.Contains)];

    // Videos are only added to a channel, so only new ones are downloaded by default. A full diff also follows
    // reordered playlists. Links are https://www.youtube.com/watch?v=<id>, which are stable, so they are the item keys.
    public static GalleryUpdateStrategy DefaultUpdateStrategy => GalleryUpdateStrategy.NewItemsOnly;

    public static GalleryUpdateStrategy[] SupportedUpdateStrategies =>
        [GalleryUpdateStrategy.NewItemsOnly, GalleryUpdateStrategy.FullDiff];

    // Channels list videos and posts newest first; playlists in their own order, usually added at the end
    public NewItemPlacement NewItemPlacement => _isPlaylist ? NewItemPlacement.End : NewItemPlacement.Start;
    public GalleryUpdateContext? UpdateContext { get; set; }

    private bool _isPlaylist;

    /// <summary>Item keys of the post images the last <see cref="Parse"/> returned, by URL.</summary>
    private readonly Dictionary<string, string> _itemKeys = [];

    public YoutubeParser(WebDriver driver, Dictionary<string, string> requestHeaders,
                         FilenameScheme filenameScheme = FilenameScheme.Original) : base(driver,
        requestHeaders, IHtmlParser.GetFilenameScheme<YoutubeParser>(filenameScheme))
    {
    }

    /// <summary>
    ///     Gets the videos of a video, channel (or one of its tabs) or playlist through yt-dlp, and the images of a
    ///     channel's posts for a /posts URL, or for a whole channel when <see cref="YoutubeSettings.IncludePosts"/> is
    ///     set
    /// </summary>
    /// <returns>A RipInfo object containing the image links and the directory name</returns>
    public override async Task<RipInfo> Parse(CancellationToken cancellationToken = default)
    {
        if (FilenameScheme != FilenameScheme.Original)
        {
            Logger.Warning(
                "YoutubeParser only supports Original filename scheme. Files will be saved with original filenames.");
        }

        _itemKeys.Clear();
        var url = TrimUrl(GivenUrl);
        var tab = GetChannelTab(url);
        _isPlaylist = url.Contains("/playlist", StringComparison.OrdinalIgnoreCase);

        if (tab is "posts" or "community")
        {
            var posts = await GetPosts(url, cancellationToken);
            return await RipInfo.FromUrlListAsync(posts.Links, ChannelDirName(posts.ChannelName, posts.Handle),
                FilenameScheme);
        }

        var available = AvailableFeatureManager.AvailableFeatures.HasFeature(FeatureKeys.YtDlp,
            () => ProcessRunner.CheckForProcess("yt-dlp", "--version"));
        if (!available)
        {
            Logger.Error("yt-dlp is not available. Cannot parse YouTube without yt-dlp.");
            throw new FeatureNotAvailableException(FeatureKeys.YtDlp);
        }

        var metadataArgs = new SubprocessArgs("yt-dlp")
                          .WithArgs("--flat-playlist", "--dump-single-json", "--encoding", "utf-8", "--", url)
                          .EnableOutputCapture()
                          .EnableErrorCapture();
        var (exitCode, output, error) = await RunSubprocess(metadataArgs, cancellationToken: cancellationToken);
        if (exitCode != 0 || string.IsNullOrWhiteSpace(output))
        {
            Logger.Error("yt-dlp failed with exit code {ExitCode}. Error: {Error}", exitCode, error);
            throw new RipperException("yt-dlp subprocess failed");
        }

        var json = JsonSerializer.Deserialize<YtDlpInfo>(output)!;
        if (json.Entries is null)
        {
            return await ParseSingleVideo(json);
        }

        var links = GetVideoLinks(FlattenEntries(json.Entries));
        var wholeChannel = !_isPlaylist && tab is null && IsChannelUrl(url);
        if (wholeChannel && SiteSettings.Read<YoutubeSettings>(ParserName).IncludePosts)
        {
            links.AddRange((await GetPosts(url + "/posts", cancellationToken)).Links);
        }

        var dirName = ChannelDirName(json.Channel ?? json.Uploader, json.UploaderId ?? json.ChannelId);
        return await RipInfo.FromUrlListAsync(links, dirName, FilenameScheme);
    }

    /// <summary>Post images are keyed by post id and position, the rest (videos) by URL.</summary>
    public string GetItemKey(FileLink link) => _itemKeys.GetValueOrDefault(link.Url, link.Url);

    private static string GetPostItemKey(string postId, int index) => $"post:{postId}/{index}";

    /// <summary>
    ///     Gets the images of a channel's posts, named <c>&lt;post id&gt;_&lt;index&gt;</c>. With
    ///     <see cref="GalleryUpdateStrategy.NewItemsOnly"/> paging stops at the first post ripped before and only new
    ///     posts are returned.
    /// </summary>
    private async Task<(List<StringFileLinkWrapper> Links, string? ChannelName, string? Handle)> GetPosts(
        string postsUrl, CancellationToken cancellationToken)
    {
        var newOnly = UpdateContext?.Strategy == GalleryUpdateStrategy.NewItemsOnly;
        bool IsKnown(string postId) => newOnly && UpdateContext!.IsKnown(GetPostItemKey(postId, 0));

        var scraper = new YoutubePostsScraper(HttpClient, Config.UserAgent);
        var posts = await scraper.GetPostsAsync(postsUrl, IsKnown, cancellationToken);
        var images = posts.Images.Where(image => !IsKnown(image.PostId)).ToList();
        Logger.Information("Found {Count} post images on {Url}", images.Count, postsUrl);

        var links = new List<StringFileLinkWrapper>();
        foreach (var image in images)
        {
            // The URL doesn't show the format, and originals can be PNG, JPEG or WebP
            var extension = await scraper.GetExtensionAsync(image.Url, cancellationToken);
            var link = FileLink.WithFilename(image.Url, $"{image.PostId}_{image.Index}{extension}", FilenameScheme);
            _itemKeys[link.Url] = GetPostItemKey(image.PostId, image.Index);
            links.Add(link);
        }

        return (links, posts.ChannelName, posts.Handle);
    }

    private static string ChannelDirName(string? displayName, string? username) =>
        displayName is null
            ? "Unknown Channel"
            : username is null
                ? displayName
                : $"{displayName} ({username})";

    // Channel paths that take an id/name segment after them, e.g. /channel/UC..., unlike /@handle
    private static readonly string[] ChannelPathPrefixes = ["channel", "c", "user"];
    private static readonly string[] ChannelTabs = ["videos", "shorts", "streams", "posts", "community"];

    private static bool IsChannelUrl(string url)
    {
        var parts = url.Split('/');
        return parts.Length > 3
               && (parts[3].StartsWith('@')
                   || ChannelPathPrefixes.Contains(parts[3], StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>The tab a trimmed channel URL ends in, lowercased, or null for a whole channel or another URL.</summary>
    private static string? GetChannelTab(string url)
    {
        var last = url.Split('/')[^1].Split('?', '#')[0].ToLowerInvariant();
        return IsChannelUrl(url) && ChannelTabs.Contains(last) ? last : null;
    }

    /// <summary>
    ///     Cuts the url down to the channel, playlist or video it points at, keeping an explicit tab (/videos, /shorts,
    ///     /streams, /posts) so only that tab is ripped
    /// </summary>
    private static string TrimUrl(string url)
    {
        // [0] "https:", [1] "", [2] host, [3] first path segment
        var parts = url.Split('/');
        var keep = parts.Length > 4 && ChannelPathPrefixes.Contains(parts[3], StringComparer.OrdinalIgnoreCase)
            ? 5
            : 4;
        if (parts.Length > keep
            && ChannelTabs.Contains(parts[keep].Split('?', '#')[0], StringComparer.OrdinalIgnoreCase))
        {
            keep++;
        }

        return parts.Take(keep).Join('/');
    }

    /// <summary>
    ///     A bare channel url lists its tabs (Videos, Shorts, Live) as nested playlists that all carry the channel id,
    ///     so the videos have to be pulled out of them
    /// </summary>
    private static IEnumerable<YtDlpInfo> FlattenEntries(IEnumerable<YtDlpInfo> entries)
    {
        return entries.SelectMany(entry => entry.Entries is not null ? FlattenEntries(entry.Entries) : [entry]);
    }

    private List<StringFileLinkWrapper> GetVideoLinks(IEnumerable<YtDlpInfo> entries)
    {
        return entries.Select(entry =>
        {
            var title = entry.Title!;
            var id = entry.Id!;
            var videoUrl = $"https://www.youtube.com/watch?v={id}";
            return FileLink.WithFilename(videoUrl, $"{title}.webm", FilenameScheme,
                filenameCleaning: FilenameCleaning.Full);
        }).ToStringFileLinkWrapperList();
    }

    private Task<RipInfo> ParseSingleVideo(YtDlpInfo json)
    {
        var title = json.Title ?? "Unknown Video";
        var id = json.Id!;
        var videoUrl = $"https://www.youtube.com/watch?v={id}";

        var fileLink = FileLink.WithFilename(videoUrl, $"{title}.webm", FilenameScheme,
            filenameCleaning: FilenameCleaning.Full);
        List<StringFileLinkWrapper> images = [fileLink];

        return RipInfo.FromUrlListAsync(images, title, FilenameScheme);
    }
    
    public static string NormalizeUrl(string url)
    {
        return UrlUtility.NormalizeUrl(url, strict: false, "v");
    }

    /// <summary>The subset of yt-dlp's --dump-single-json output that is used. Playlist entries share the shape.</summary>
    private class YtDlpInfo
    {
        [JsonPropertyName("id")]
        public string? Id { get; set; }

        [JsonPropertyName("title")]
        public string? Title { get; set; }

        [JsonPropertyName("channel")]
        public string? Channel { get; set; }

        [JsonPropertyName("channel_id")]
        public string? ChannelId { get; set; }

        [JsonPropertyName("uploader")]
        public string? Uploader { get; set; }

        [JsonPropertyName("uploader_id")]
        public string? UploaderId { get; set; }

        [JsonPropertyName("entries")]
        public List<YtDlpInfo>? Entries { get; set; }
    }

    private class SubprocessArgs
    {
        public string Executable { get; set; }
        public List<string> Arguments { get; set; }
        public bool CaptureOutput { get; set; }
        public bool CaptureError { get; set; }

        public SubprocessArgs(string executable)
        {
            Executable = executable;
            Arguments = [];
        }

        public SubprocessArgs WithArg(string arg)
        {
            Arguments.Add(arg);
            return this;
        }

        public SubprocessArgs WithArgs(params string[] args)
        {
            Arguments.AddRange(args);
            return this;
        }

        public SubprocessArgs EnableOutputCapture()
        {
            CaptureOutput = true;
            return this;
        }

        public SubprocessArgs EnableErrorCapture()
        {
            CaptureError = true;
            return this;
        }

    }

    private static async Task<(int, string?, string? )> RunSubprocess(SubprocessArgs args,
                                                                      CancellationToken cancellationToken = default)
    {
        using var process = new Process();
        process.StartInfo = new ProcessStartInfo
        {
            FileName = args.Executable,
            RedirectStandardOutput = args.CaptureOutput,
            StandardOutputEncoding = args.CaptureOutput ? Encoding.UTF8 : null,
            RedirectStandardError = args.CaptureError,
            StandardErrorEncoding = args.CaptureError ? Encoding.UTF8 : null,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var argument in args.Arguments)
        {
            process.StartInfo.ArgumentList.Add(argument);
        }

        string? output = null;
        if (args.CaptureOutput)
        {
            output = "";
            process.OutputDataReceived += (_, eventArgs) =>
            {
                if (eventArgs.Data is not null)
                {
                    output += eventArgs.Data + "\n";
                }
            };
        }

        string? error = null;
        if (args.CaptureError)
        {
            error = "";
            process.ErrorDataReceived += (_, eventArgs) =>
            {
                if (eventArgs.Data is not null)
                {
                    error += eventArgs.Data + "\n";
                }
            };
        }

        process.Start();
        if (args.CaptureOutput)
        {
            process.BeginOutputReadLine();
        }

        if (args.CaptureError)
        {
            process.BeginErrorReadLine();
        }

        await process.WaitForExitAsync(cancellationToken: cancellationToken);
        var exitCode = process.ExitCode;
        return (exitCode, output, error);
    }
}