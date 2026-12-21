using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using NicheImageRipper.Sdk.Configuration;
using NicheImageRipper.Sdk.Features;
using Serilog;

namespace NicheImageRipper.Sdk.Utility;

/// <summary>
///     Finds the ffmpeg executable to run, per <see cref="GeneralConfig.FfmpegSource"/>: one already installed (a set
///     path or PATH), or a copy downloaded into the data folder. Auto, the first-run state, uses PATH if ffmpeg is there
///     and downloads otherwise, then saves which it picked.
/// </summary>
/// <remarks>
///     Downloads come from yt-dlp's FFmpeg-Builds (the builds yt-dlp recommends), checked against the release's
///     SHA-256 list. Windows (x64, x86, arm64) and Linux (x64, arm64) builds exist; on other platforms only an
///     installed ffmpeg can be used.
/// </remarks>
public static class FfmpegProvider
{
    private static readonly ILogger Logger = Log.ForContext(typeof(FfmpegProvider));

    internal const string ReleaseUrl = "https://github.com/yt-dlp/FFmpeg-Builds/releases/download/latest/";
    internal const string ChecksumsFileName = "checksums.sha256";

    /// <summary>How long after a failed download before trying again, so every queued video doesn't retry it.</summary>
    private static readonly TimeSpan DownloadRetryCooldown = TimeSpan.FromMinutes(10);

    public static string ExecutableName { get; } = OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg";

    /// <summary>Folder the downloaded ffmpeg (and ffprobe) live in.</summary>
    public static string BundledDirectory => AppData.GetPath("tools", "ffmpeg");

    public static string BundledExecutable => Path.Combine(BundledDirectory, ExecutableName);

    /// <summary>The release asset for this machine, or null if no build is published for it.</summary>
    public static string? PlatformAssetName { get; } =
        GetAssetName(OperatingSystem.IsWindows(), OperatingSystem.IsLinux(), RuntimeInformation.OSArchitecture);

    public static bool CanDownload => PlatformAssetName is not null;

    private static readonly HttpClient Http = CreateHttpClient();
    private static readonly Lock DownloadLock = new();
    private static Task<string?>? _downloadTask;
    private static DateTime _lastDownloadFailure = DateTime.MinValue;

    /// <summary>
    ///     Full path of the ffmpeg to run under the current settings, downloading it first if they call for that and
    ///     it isn't there yet. Null if there's no usable ffmpeg. Also records the result as the
    ///     <see cref="FeatureKeys.Ffmpeg"/> feature. Concurrent callers share one download; cancelling only stops this
    ///     caller waiting for it.
    /// </summary>
    public static async Task<string?> GetPathAsync(CancellationToken cancellationToken = default)
    {
        var config = Config.Instance;
        var path = config.FfmpegSource switch
        {
            FfmpegSource.System => FindSystem(config.FfmpegPath),
            FfmpegSource.Download => await GetBundledAsync(cancellationToken),
            _ => await ResolveAutoAsync(config, cancellationToken),
        };

        AvailableFeatureManager.AvailableFeatures.SetFeature(FeatureKeys.Ffmpeg, path is not null);
        return path;
    }

    /// <summary>
    ///     Resolves ffmpeg in the background (downloading it on first run if it isn't on PATH) and logs the outcome.
    ///     Called at startup and when the ffmpeg settings change, so the download doesn't wait for the first video.
    /// </summary>
    public static Task EnsureInBackground()
    {
        return Task.Run(async () =>
        {
            try
            {
                var path = await GetPathAsync();
                if (path is not null)
                {
                    Logger.Information("Using ffmpeg at {Path}", path);
                    return;
                }

                Logger.Warning("ffmpeg not available ({Reason}). HLS videos can't be downloaded.",
                    DescribeUnavailable(Config.Instance));
            }
            catch (Exception e)
            {
                Logger.Error(e, "Failed to set up ffmpeg");
            }
        });
    }

    private static string DescribeUnavailable(GeneralConfig config) => config.FfmpegSource switch
    {
        FfmpegSource.System when !string.IsNullOrWhiteSpace(config.FfmpegPath) =>
            $"no ffmpeg at the set path '{config.FfmpegPath}'",
        FfmpegSource.System => "not on PATH; set its path or switch to Download in settings",
        _ when !CanDownload => "not on PATH, and there's no build to download for this platform; install it",
        _ => "the download failed; see the log",
    };

    private static async Task<string?> ResolveAutoAsync(GeneralConfig config, CancellationToken cancellationToken)
    {
        if (FindOnPath(Environment.GetEnvironmentVariable("PATH"), ExecutableName) is { } onPath)
        {
            Logger.Information("Found ffmpeg on PATH; using it from now on (change this in settings)");
            SaveResolvedSource(config, FfmpegSource.System);
            return onPath;
        }

        // A copy downloaded earlier whose choice never got saved (e.g. the app closed first)
        if (File.Exists(BundledExecutable))
        {
            SaveResolvedSource(config, FfmpegSource.Download);
            return BundledExecutable;
        }

        if (!CanDownload)
        {
            return null;
        }

        Logger.Information("ffmpeg isn't on PATH; downloading it");
        var bundled = await GetBundledAsync(cancellationToken);
        if (bundled is not null)
        {
            SaveResolvedSource(config, FfmpegSource.Download);
        }

        // Left at Auto on failure so the next run checks PATH again before retrying the download
        return bundled;
    }

    /// <summary>Replaces Auto with what it resolved to, unless the user picked something meanwhile.</summary>
    private static void SaveResolvedSource(GeneralConfig config, FfmpegSource source)
    {
        lock (DownloadLock)
        {
            if (config.FfmpegSource != FfmpegSource.Auto)
            {
                return;
            }

            config.FfmpegSource = source;
        }

        try
        {
            config.SaveConfig();
        }
        catch (Exception e)
        {
            Logger.Warning(e, "Couldn't save the ffmpeg source; it will be detected again next run");
        }
    }

    /// <summary>An installed ffmpeg: <paramref name="configuredPath"/> if set, otherwise the one on PATH.</summary>
    internal static string? FindSystem(string? configuredPath)
    {
        return string.IsNullOrWhiteSpace(configuredPath)
            ? FindOnPath(Environment.GetEnvironmentVariable("PATH"), ExecutableName)
            : ResolveConfiguredPath(configuredPath, ExecutableName);
    }

    /// <summary>
    ///     The ffmpeg a user-entered path points at: the executable itself, or a folder holding it (directly or in a
    ///     <c>bin</c> subfolder, as ffmpeg archives unpack). Quotes and environment variables are allowed. Null if
    ///     there's no such file.
    /// </summary>
    internal static string? ResolveConfiguredPath(string configuredPath, string executableName)
    {
        var path = Environment.ExpandEnvironmentVariables(configuredPath.Trim().Trim('"'));
        if (path == "")
        {
            return null;
        }

        if (File.Exists(path))
        {
            return Path.GetFullPath(path);
        }

        if (!Directory.Exists(path))
        {
            return null;
        }

        foreach (var candidate in new[] { Path.Combine(path, executableName), Path.Combine(path, "bin", executableName) })
        {
            if (File.Exists(candidate))
            {
                return Path.GetFullPath(candidate);
            }
        }

        return null;
    }

    /// <summary>Full path of <paramref name="executableName"/> in the first PATH folder that has it, or null.</summary>
    internal static string? FindOnPath(string? pathVariable, string executableName)
    {
        foreach (var entry in (pathVariable ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var directory = entry.Trim().Trim('"');
            if (directory == "")
            {
                continue;
            }

            try
            {
                var candidate = Path.Combine(directory, executableName);
                if (File.Exists(candidate))
                {
                    return Path.GetFullPath(candidate);
                }
            }
            catch (ArgumentException)
            {
                // A malformed PATH entry; skip it
            }
        }

        return null;
    }

    /// <summary>yt-dlp FFmpeg-Builds asset for an OS and CPU, or null if none is published for it.</summary>
    internal static string? GetAssetName(bool isWindows, bool isLinux, Architecture architecture)
    {
        var platform = (isWindows, isLinux, architecture) switch
        {
            (true, _, Architecture.X64) => "win64",
            (true, _, Architecture.X86) => "win32",
            (true, _, Architecture.Arm64) => "winarm64",
            (_, true, Architecture.X64) => "linux64",
            (_, true, Architecture.Arm64) => "linuxarm64",
            _ => null,
        };

        if (platform is null)
        {
            return null;
        }

        return $"ffmpeg-master-latest-{platform}-gpl" + (isWindows ? ".zip" : ".tar.xz");
    }

    /// <summary>The hex SHA-256 listed for <paramref name="fileName"/> in a <c>sha256sum</c>-style file, or null.</summary>
    internal static string? ParseChecksum(string checksums, string fileName)
    {
        foreach (var line in checksums.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries);
            // sha256sum marks binary-mode entries with a leading '*'
            if (parts.Length == 2 && parts[1].TrimStart('*') == fileName)
            {
                return parts[0].ToLowerInvariant();
            }
        }

        return null;
    }

    private static async Task<string?> GetBundledAsync(CancellationToken cancellationToken)
    {
        if (File.Exists(BundledExecutable))
        {
            return BundledExecutable;
        }

        Task<string?> task;
        lock (DownloadLock)
        {
            if (_downloadTask is null)
            {
                if (DateTime.UtcNow - _lastDownloadFailure < DownloadRetryCooldown)
                {
                    return null;
                }

                _downloadTask = Task.Run(DownloadAndRecordAsync);
            }

            task = _downloadTask;
        }

        return await task.WaitAsync(cancellationToken);
    }

    private static async Task<string?> DownloadAndRecordAsync()
    {
        string? path = null;
        try
        {
            path = await DownloadAsync();
        }
        catch (Exception e)
        {
            Logger.Error(e, "Failed to download ffmpeg");
        }
        finally
        {
            lock (DownloadLock)
            {
                if (path is null)
                {
                    _lastDownloadFailure = DateTime.UtcNow;
                }

                _downloadTask = null;
            }
        }

        return path;
    }

    private static async Task<string?> DownloadAsync()
    {
        if (PlatformAssetName is not { } asset)
        {
            Logger.Warning("No ffmpeg build to download for {Os} {Arch}; install ffmpeg and set it in settings",
                RuntimeInformation.OSDescription, RuntimeInformation.OSArchitecture);
            return null;
        }

        var toolsDirectory = AppData.EnsureDirectory("tools");
        var workDirectory = Path.Combine(toolsDirectory, $"ffmpeg-download-{Guid.NewGuid():N}");
        Directory.CreateDirectory(workDirectory);
        try
        {
            var checksums = await Http.GetStringAsync(ReleaseUrl + ChecksumsFileName);
            var expectedHash = ParseChecksum(checksums, asset)
                               ?? throw new InvalidDataException($"{ChecksumsFileName} has no entry for {asset}");

            var archivePath = Path.Combine(workDirectory, asset);
            await DownloadFileAsync(ReleaseUrl + asset, archivePath);

            string actualHash;
            await using (var stream = File.OpenRead(archivePath))
            {
                actualHash = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream));
            }

            if (actualHash != expectedHash)
            {
                throw new InvalidDataException(
                    $"Checksum mismatch for {asset}: expected {expectedHash}, got {actualHash}");
            }

            var extractDirectory = Path.Combine(workDirectory, "extract");
            Directory.CreateDirectory(extractDirectory);
            await ExtractAsync(archivePath, extractDirectory);

            var extracted = Directory.GetFiles(extractDirectory, ExecutableName, SearchOption.AllDirectories)
                                     .FirstOrDefault()
                            ?? throw new InvalidDataException($"{asset} has no {ExecutableName}");
            var binDirectory = Path.GetDirectoryName(extracted)!;

            // Keep the build's licence alongside the binaries
            var license = Directory.GetFiles(extractDirectory, "LICENSE*", SearchOption.AllDirectories).FirstOrDefault();
            if (license is not null)
            {
                File.Copy(license, Path.Combine(binDirectory, Path.GetFileName(license)), overwrite: true);
            }

            if (Directory.Exists(BundledDirectory))
            {
                Directory.Delete(BundledDirectory, recursive: true);
            }

            Directory.Move(binDirectory, BundledDirectory);

            if (!ProcessRunner.CheckForProcess(BundledExecutable, "-version"))
            {
                throw new InvalidOperationException($"The downloaded {BundledExecutable} doesn't run");
            }

            Logger.Information("Downloaded ffmpeg to {Path}", BundledDirectory);
            return BundledExecutable;
        }
        finally
        {
            try
            {
                Directory.Delete(workDirectory, recursive: true);
            }
            catch (Exception e)
            {
                Logger.Debug(e, "Couldn't delete {Directory}", workDirectory);
            }
        }
    }

    private static async Task DownloadFileAsync(string url, string destination)
    {
        using var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength;
        Logger.Information("Downloading {Url} ({Size})", url,
            total is { } bytes ? $"{bytes / (1024.0 * 1024.0):F0} MB" : "unknown size");

        await using var source = await response.Content.ReadAsStreamAsync();
        await using var target = File.Create(destination);
        var buffer = new byte[81920];
        long received = 0;
        var nextReport = 25;
        int read;
        while ((read = await source.ReadAsync(buffer)) > 0)
        {
            await target.WriteAsync(buffer.AsMemory(0, read));
            received += read;
            if (total is > 0 && received * 100 / total.Value >= nextReport)
            {
                Logger.Information("ffmpeg download {Percent}%", nextReport);
                nextReport += 25;
            }
        }
    }

    private static async Task ExtractAsync(string archivePath, string destination)
    {
        if (archivePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            await ZipFile.ExtractToDirectoryAsync(archivePath, destination);
            return;
        }

        // .NET can't read xz, but every Linux the builds target has tar (which keeps the executable bit)
        var (exitCode, _, error) = await ProcessRunner.RunSubprocess("tar", ["-xJf", archivePath, "-C", destination],
            captureError: true);
        if (exitCode != 0)
        {
            throw new InvalidOperationException($"tar failed ({exitCode}): {error}");
        }
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(AppUserAgent.Name);
        return client;
    }
}
