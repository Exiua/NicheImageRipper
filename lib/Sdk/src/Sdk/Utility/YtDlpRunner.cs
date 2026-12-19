using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.Exceptions;
using NicheImageRipper.Sdk.Features;
using Serilog;

namespace NicheImageRipper.Sdk.Utility;

public static class YtDlpRunner
{
    private static readonly ILogger Logger = Log.ForContext(typeof(YtDlpRunner));

    /// <summary>Runs yt-dlp against the given link once, logging the exit code on failure.</summary>
    public static async Task<bool> RunYtDlp(FileLink link, string path, string startMessage, string endMessage,
                                            CancellationToken cancellationToken = default)
    {
        var (exitCode, _, _) = await RunYtDlpCapture(link, path, [], startMessage, endMessage, cancellationToken);
        if (exitCode != 0)
        {
            Logger.Error("Failed to run yt-dlp: {ExitCode}", exitCode);
        }

        return exitCode == 0;
    }

    /// <summary>
    ///     <c>--ffmpeg-location</c> pointing yt-dlp at the ffmpeg <see cref="FfmpegProvider"/> picked (it merges
    ///     separate video and audio streams with it), or nothing if there's none, leaving yt-dlp to its own lookup.
    /// </summary>
    public static async Task<string[]> FfmpegLocationArgsAsync(CancellationToken cancellationToken = default)
    {
        var ffmpeg = await FfmpegProvider.GetPathAsync(cancellationToken);
        return ffmpeg is null ? [] : ["--ffmpeg-location", ffmpeg];
    }

    /// <summary>
    ///     Runs yt-dlp against the given link once with <paramref name="extraArgs"/> added before the URL, returning
    ///     the exit code and captured output so the caller can decide whether/how to retry. yt-dlp writes its
    ///     <c>ERROR:</c> lines to stderr.
    /// </summary>
    public static async Task<(int ExitCode, string? Output, string? Error)> RunYtDlpCapture(
        FileLink link, string path, IReadOnlyList<string> extraArgs, string startMessage, string endMessage,
        CancellationToken cancellationToken = default)
    {
        var available = AvailableFeatureManager.AvailableFeatures.HasFeature(FeatureKeys.YtDlp,
            () => ProcessRunner.CheckForProcess("yt-dlp", "--version"));
        if (!available)
        {
            throw new FeatureNotAvailableException(FeatureKeys.YtDlp);
        }

        var parent = Directory.GetParent(path)!.FullName;
        var filename = Path.GetFileName(path);
        List<string> cmd = ["--force-overwrites", "-P", parent, "-o", filename];
        if (link.Referer != "")
        {
            cmd.AddRange(["--add-headers", $"Referer:{link.Referer}"]);
        }

        cmd.AddRange(await FfmpegLocationArgsAsync(cancellationToken));
        cmd.AddRange(extraArgs);
        cmd.AddRange(["--", link.Url]);

        Logger.Debug("yt-dlp {cmd}", string.Join(" ", cmd));
        return await ProcessRunner.RunSubprocess("yt-dlp", cmd.ToArray(), true, true,
            startMessage: startMessage, endMessage: endMessage, cancellationToken: cancellationToken);
    }
}
