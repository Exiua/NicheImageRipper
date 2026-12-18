using NicheImageRipper.Sdk.Configuration;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.FileDownloading;
using NicheImageRipper.Sdk.Utility;
using Serilog;

namespace NicheImageRipper.SiteModules.Modules.Youtube;

public sealed class YoutubeVideoDownloadStrategy : IFileDownloadStrategy
{
    private static readonly ILogger Logger = Log.ForContext<YoutubeVideoDownloadStrategy>();

    /// <summary>
    ///     Paces yt-dlp's own requests: 1 s between the extraction requests and a random 3-8 s before the download.
    ///     Ripping a channel back to back trips YouTube's "confirm you're not a bot" check after ~100 videos.
    /// </summary>
    private static readonly string[] SleepArgs =
        ["--sleep-requests", "1", "--sleep-interval", "3", "--max-sleep-interval", "8"];

    /// <summary>Waits before each retry after YouTube throttles us; the flag clears after a few quiet minutes.</summary>
    private static readonly TimeSpan[] ThrottleBackoff =
        [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(10)];

    /// <summary>yt-dlp error text YouTube produces when it's throttling, rather than the video itself failing.</summary>
    private static readonly string[] ThrottleMarkers =
        ["not a bot", "HTTP Error 403", "HTTP Error 429", "rate-limited", "rate limit"];

    private static bool _warnedNoCookies;

    public IEnumerable<LinkInfo> HandlesLinkInfo => [YoutubeLinkInfo.YoutubeVideo];
    public bool SupportsPostProcessing => false;

    public async Task<DownloadResult> DownloadAsync(FileLink link, string imagePath, DownloadContext context,
                                                    CancellationToken cancellationToken = default)
    {
        var hasCookies = YoutubeCookies.Exists;
        // Off by default so the account behind the cookies is only used where it's needed (age-restricted videos)
        var useCookies = SiteSettings.Read<YoutubeSettings>(YoutubeParser.ParserName).UseCookies;
        if (useCookies && !hasCookies && !_warnedNoCookies)
        {
            _warnedNoCookies = true;
            Logger.Warning("Use cookies is on for YouTube, but no cookies are saved; paste them in the youtube site config");
        }

        useCookies &= hasCookies;
        for (var throttled = 0; ;)
        {
            var extraArgs = useCookies ? [..SleepArgs, "--cookies", YoutubeCookies.FilePath] : SleepArgs;
            var (exitCode, output, error) = await YtDlpRunner.RunYtDlpCapture(link, imagePath, extraArgs,
                "Starting youtube-dl download", "youtube-dl download finished", cancellationToken);
            if (exitCode == 0)
            {
                return DownloadResult.Success();
            }

            Logger.Error("Failed to run yt-dlp: {ExitCode}", exitCode);
            // yt-dlp writes its ERROR lines to stderr
            var text = $"{output}\n{error}";
            if (!useCookies && (text.Contains("age-restricted") || text.Contains("confirm your age")))
            {
                if (!hasCookies)
                {
                    Logger.Error("Video is age-restricted; paste YouTube cookies in the youtube site config to download it");
                    return DownloadResult.Failed("Age-restricted, no cookies");
                }

                Logger.Information("Video is age-restricted, trying again with cookies");
                useCookies = true;
                continue;
            }

            if (!ThrottleMarkers.Any(marker => text.Contains(marker, StringComparison.OrdinalIgnoreCase)))
            {
                return DownloadResult.Failed();
            }

            if (throttled == ThrottleBackoff.Length)
            {
                Logger.Error("YouTube is still throttling after {Attempts} backoffs, giving up on {Url}",
                    ThrottleBackoff.Length, link.Url);
                return DownloadResult.Failed("Throttled by YouTube");
            }

            var delay = ThrottleBackoff[throttled++];
            Logger.Warning("YouTube is throttling downloads, waiting {Delay} before retrying {Url} ({Attempt}/{Max})",
                delay, link.Url, throttled, ThrottleBackoff.Length);
            await Task.Delay(delay, cancellationToken);
        }
    }
}
