using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using NicheImageRipper.Sdk.Common.ExtensionMethods;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.Exceptions;
using NicheImageRipper.Sdk.Features;
using NicheImageRipper.Sdk.SiteParsing;
using NicheImageRipper.Sdk.Utility;
using WebDriver = NicheImageRipper.Sdk.Driver.WebDriver;

namespace NicheImageRipper.SiteModules.Modules.Youtube;

public class YoutubeParser : HtmlParser, IHtmlParser, INormalizingHtmlParser, IUpdatableHtmlParser
{
    public static string ParserName => "youtube";
    public static string[] SupportedUrls => ["https://www.youtube.com/"];
    protected override bool RequiresNavigation => false;
    public static IReadOnlyList<(string Pattern, UrlMatchKind Kind)> NormalizationPatterns { get; } =
        [("youtube.com", UrlMatchKind.Contains), ("youtu.be", UrlMatchKind.Contains)];

    // Videos are only added to a channel, so only new ones are downloaded by default. A full diff also follows
    // reordered playlists. Links are https://www.youtube.com/watch?v=<id>, which are stable, so they are the item keys.
    public static GalleryUpdateStrategy DefaultUpdateStrategy => GalleryUpdateStrategy.NewItemsOnly;

    public static GalleryUpdateStrategy[] SupportedUpdateStrategies =>
        [GalleryUpdateStrategy.NewItemsOnly, GalleryUpdateStrategy.FullDiff];

    // Channels list videos newest first; playlists in their own order, usually added at the end
    public NewItemPlacement NewItemPlacement => _isPlaylist ? NewItemPlacement.End : NewItemPlacement.Start;
    public GalleryUpdateContext? UpdateContext { get; set; }

    private bool _isPlaylist;

    public YoutubeParser(WebDriver driver, Dictionary<string, string> requestHeaders,
                         FilenameScheme filenameScheme = FilenameScheme.Original) : base(driver,
        requestHeaders, IHtmlParser.GetFilenameScheme<YoutubeParser>(filenameScheme))
    {
    }

    /// <summary>
    ///     Parses  the HTML for site and extracts the relevant information necessary for downloading images from the site
    /// </summary>
    /// <returns>A RipInfo object containing the image links and the directory name</returns>
    public override async Task<RipInfo> Parse(CancellationToken cancellationToken = default)
    {
        var available = AvailableFeatureManager.AvailableFeatures.HasFeature(FeatureKeys.YtDlp,
            () => ProcessRunner.CheckForProcess("yt-dlp", "--version"));
        if (!available)
        {
            Logger.Error("yt-dlp is not available. Cannot parse YouTube without yt-dlp.");
            throw new FeatureNotAvailableException(FeatureKeys.YtDlp);
        }

        if (FilenameScheme != FilenameScheme.Original)
        {
            Logger.Warning(
                "YoutubeParser only supports Original filename scheme. Files will be saved with original filenames.");
        }

        var url = GivenUrl.Split("/").Take(4).Join('/');
        _isPlaylist = url.Contains("/playlist", StringComparison.OrdinalIgnoreCase);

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

        return json.Entries is not null
            ? await ParseChannel(json, json.Entries)
            : await ParseSingleVideo(json);
    }

    private Task<RipInfo> ParseChannel(YtDlpInfo json, List<YtDlpInfo> entries)
    {
        var displayName = json.Channel ?? json.Uploader;
        var username = json.UploaderId ?? json.ChannelId;
        var dirName = displayName is null
            ? "Unknown Channel"
            : username is null
                ? displayName
                : $"{displayName} ({username})";

        var images = entries.Select(entry =>
        {
            var title = entry.Title!;
            var id = entry.Id!;
            var videoUrl = $"https://www.youtube.com/watch?v={id}";
            return FileLink.WithFilename(videoUrl, $"{title}.webm", FilenameScheme,
                filenameCleaning: FilenameCleaning.Full);
        }).ToStringFileLinkWrapperList();

        return RipInfo.FromUrlListAsync(images, dirName, FilenameScheme);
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