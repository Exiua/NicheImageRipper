using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using NicheImageRipper.Sdk.Common.ExtensionMethods;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Exceptions;
using NicheImageRipper.Sdk.SiteParsing;
using NicheImageRipper.Sdk.Utility;

namespace NicheImageRipper.Sdk.FileDownloading;

public sealed class GenericHttpDownloadStrategy : IFileDownloadStrategy
{

    /// <summary>Bytes read from the response per write; the size .NET's own stream copies use.</summary>
    private const int DownloadBufferSize = 81920;

    /// <summary>Pause after a forced disconnect from a domain without an <see cref="IRateLimitRule"/> to back off.</summary>
    private static readonly TimeSpan DefaultForcedDisconnectBackoff = TimeSpan.FromSeconds(5);

    /// <summary>Minimum downloaded file size, unless an <see cref="IMinimumFileSizeRule"/> overrides it.</summary>
    public const long DefaultMinimumFileSize = 1024; // 1KB

    /// <inheritdoc />
    public IEnumerable<LinkInfo> HandlesLinkInfo => [LinkInfo.None];

    /// <inheritdoc />
    public async Task<DownloadResult> DownloadAsync(FileLink link, string imagePath, DownloadContext context,
                                                    CancellationToken cancellationToken = default)
    {
        if (imagePath[^1] == '/')
        {
            imagePath = imagePath[..^1];
        }

        var result = DownloadResult.Failed();
        var maxAttempts = Configuration.Config.Instance.GetMaxAttempts();
        for (var attempt = 0; attempt < maxAttempts; attempt++)
        {
            result = await AttemptDownload(link, imagePath, false, context, cancellationToken);
            if (result.Outcome is DownloadOutcome.Success or DownloadOutcome.SkipNotAFailure)
            {
                break;
            }
        }

        // Retries exhausted without success — Retry is not a valid terminal state for the caller.
        if (result.Outcome == DownloadOutcome.Retry)
        {
            result = DownloadResult.Failed(result.Reason ?? "Retries exhausted");
        }

        if (result.Outcome is not (DownloadOutcome.Success or DownloadOutcome.SkipNotAFailure))
        {
            return result;
        }

        if (result.Outcome == DownloadOutcome.Success && Path.GetExtension(imagePath) == "")
        {
            await FixMissingExtension(link, imagePath, context, cancellationToken);
        }

        return result;
    }

    private async Task FixMissingExtension(FileLink link, string imagePath, DownloadContext context,
                                           CancellationToken cancellationToken)
    {
        context.Logger.Debug("Finding correct extension for file: {ImagePath}", imagePath);
        var extension = FileUtility.GetCorrectExtension(imagePath);
        await RenameFile(imagePath, imagePath + extension, context, cancellationToken);
        var filename = Path.GetFileName(imagePath);
        var newFilename = filename + extension;
        context.Logger.Debug("Renamed file {OldFilename} to {NewFilename}", filename, newFilename);
        link.Filename = newFilename;
    }

    private async Task RenameFile(string src, string dst, DownloadContext context, CancellationToken cancellationToken)
    {
        if (!File.Exists(dst))
        {
            File.Move(src, dst);
            return;
        }

        var srcHash = await FileUtility.GetFileHash(src, cancellationToken);
        var dstHash = await FileUtility.GetFileHash(dst, cancellationToken);
        if (srcHash.SequenceEqual(dstHash))
        {
            context.Logger.Information("File already exists and is same, deleting src...");
            File.Delete(src);
        }
        else
        {
            var ext = Path.GetExtension(dst);
            var filename = Path.GetFileNameWithoutExtension(dst);
            var directory = Path.GetDirectoryName(dst)!;
            var newFilename = $"{filename} ({DateTime.Now:yyyy-MM-dd HH-mm-ss}){ext}";
            File.Move(src, Path.Combine(directory, newFilename));
            context.Logger.Information("File already exists but is different, renaming src...");
        }
    }

    private async Task<DownloadResult> AttemptDownload(FileLink link, string imagePath, bool generatingManually,
                                                        DownloadContext context, CancellationToken cancellationToken)
    {
        if (link.IsInvalid)
        {
            if (context.SiteName == "e-hentai")
            {
                // Used to force generation of unparsed links (partial-parsing approach — may fire multiple times per rip)
                throw new UrlExpiredException(context.SiteName);
            }

            throw new RipperException("Invalid ImageLink found for non-EHentai site");
        }

        var url = link.Url;
        await Task.Delay(TimeSpan.FromSeconds(context.SleepTime), cancellationToken);

        var headerModifier = context.HeaderModifiers.FirstOrDefault(m => m.AppliesTo(url, link, context));
        IReadOnlyDictionary<string, string?>? restoreMap = null;
        if (headerModifier is not null)
        {
            restoreMap = await headerModifier.ApplyAsync(context.RequestHeaders, url, link, context, cancellationToken);
        }

        context.Logger.Debug("Request Headers: {@RequestHeaders}", context.RequestHeaders);
        var resumeFrom = 0L;
        while (true)
        {
            HttpResponseMessage response;
            try
            {
                using var request = context.RequestHeaders.ToRequest(HttpMethod.Get, url);
                if (resumeFrom > 0)
                {
                    request.Headers.Range = new RangeHeaderValue(resumeFrom, null);
                    context.Logger.Information("Resuming download from byte {Offset}", resumeFrom);
                }

                response = await context.Session.SendAsync(request, HttpCompletionOption.ResponseHeadersRead,
                    cancellationToken);
            }
            catch (HttpRequestException e) when (IsForcedDisconnect(e))
            {
                return await ForcedDisconnect(new Uri(url), context, cancellationToken);
            }
            catch (HttpRequestException e) when (e.InnerException is InvalidOperationException or SocketException)
            {
                context.Logger.Error("Unable to establish a connection to {Url}", url);
                return DownloadResult.Failed("Unable to establish a connection");
            }

            if (!response.IsSuccessStatusCode)
            {
                return await HandleUnsuccessfulStatusCode(response, url, link, generatingManually, context,
                    cancellationToken);
            }

            DownloadStatus writeStatus;
            try
            {
                writeStatus = await WriteToFile(response, imagePath, resumeFrom, context, cancellationToken);
            }
            catch (DownloadTimeoutException e)
            {
                if (e.DownloadedBytesCount == resumeFrom)
                {
                    context.Logger.Warning("No progress made during download, aborting...");
                    throw;
                }

                resumeFrom += e.DownloadedBytesCount;
                continue;
            }
            catch (Exception e)
            {
                context.Logger.Debug("Exception during file write: {Exception}", e);
                throw;
            }

            switch (writeStatus)
            {
                case DownloadStatus.None:
                case DownloadStatus.Ok:
                    break;
                case DownloadStatus.ConnectionReset:
                    return DownloadResult.Failed("Connection reset");
                case DownloadStatus.Failed:
                    return DownloadResult.Failed("Write failed");
                case DownloadStatus.ForcedDisconnect:
                    // Attribute it to the last hop, like RateLimitingHandler does for 429s
                    return await ForcedDisconnect(response.RequestMessage?.RequestUri ?? new Uri(url), context,
                        cancellationToken);
                default:
                    throw new ArgumentOutOfRangeException($"Enum value not handled: {writeStatus}");
            }

            var sizeFailure = CheckDownloadedFile(ResolveSavePath(imagePath), link, context);
            if (sizeFailure is { } failure)
            {
                return failure;
            }

            // NOTE: matches original — only restored on the success path, not on any earlier `return` above.
            if (restoreMap is not null)
            {
                RestoreHeaders(context.RequestHeaders, restoreMap);
            }

            var validator = context.PostDownloadValidators.FirstOrDefault(v => v.AppliesTo(link, context));
            return validator is not null
                ? await validator.ValidateAsync(imagePath, link, context, cancellationToken)
                : DownloadResult.Success();
        }
    }

    /// <summary>
    ///     Whether the server reset or aborted the connection ("An existing connection was forcibly closed by the remote
    ///     host"). The socket error may be wrapped in IOException and/or HttpRequestException.
    /// </summary>
    internal static bool IsForcedDisconnect(Exception e)
    {
        for (var current = e; current is not null; current = current.InnerException)
        {
            if (current is SocketException { SocketErrorCode: SocketError.ConnectionReset or SocketError.ConnectionAborted })
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Treats a forced disconnect like a 429 without Retry-After: some sites drop connections instead of answering
    ///     429 when they're hit too hard, so the domain is backed off and the download retried after the pause.
    ///     Domains without a rate limit rule wait out <see cref="DefaultForcedDisconnectBackoff"/> here instead,
    ///     capped by the site's max backoff.
    /// </summary>
    private static async Task<DownloadResult> ForcedDisconnect(Uri uri, DownloadContext context,
                                                               CancellationToken cancellationToken)
    {
        context.Logger.Warning("{Host} forcibly closed the connection; backing off and retrying", uri.Host);
        if (!DomainRateLimiter.ReportThrottled(uri))
        {
            var maxBackoff = Configuration.Config.Instance.GetMaxBackoff(context.SiteName);
            var pause = maxBackoff < DefaultForcedDisconnectBackoff ? maxBackoff : DefaultForcedDisconnectBackoff;
            if (pause > TimeSpan.Zero)
            {
                await Task.Delay(pause, cancellationToken);
            }
        }

        return new DownloadResult(DownloadOutcome.Retry, "Connection forcibly closed by the server");
    }

    private static void RestoreHeaders(Dictionary<string, string> requestHeaders,
                                       IReadOnlyDictionary<string, string?> restoreMap)
    {
        foreach (var (key, value) in restoreMap)
        {
            if (value is null)
            {
                requestHeaders.Remove(key);
            }
            else
            {
                requestHeaders[key] = value;
            }
        }
    }

    /// <summary>
    ///     Fails files too small to be real media (error pages, placeholder images). The floor is per site: the user's
    ///     <see cref="Configuration.SettingsOverride.MinimumFileSize"/>, else the module's
    ///     <see cref="IMinimumFileSizeRule"/>, else the default. Files under the default floor must also be a recognized media type, so a
    ///     site that lowers its floor still rejects tiny error pages.
    /// </summary>
    /// <returns>The failure, or null if the file is acceptable.</returns>
    private static DownloadResult? CheckDownloadedFile(string savePath, FileLink link, DownloadContext context)
    {
        // Measured on disk rather than from the last response, which only covers the tail of a resumed download
        var size = new FileInfo(savePath).Length;
        var minimumSize = Configuration.Config.Instance.GetSiteConfig(context.SiteName)?.Overrides?.MinimumFileSize
                          ?? context.MinimumFileSizeRules.FirstOrDefault(r => r.AppliesTo(link, context))?.MinimumFileSize
                          ?? DefaultMinimumFileSize;
        if (size < minimumSize)
        {
            context.Logger.Warning("Downloaded file is very small: {SavePath} ({Size} bytes)", savePath, size);
            return DownloadResult.Failed($"File too small ({size} bytes)");
        }

        if (size < DefaultMinimumFileSize && FileUtility.GetCorrectExtension(savePath) is ".bin" or ".html")
        {
            context.Logger.Warning("Downloaded file is small and not a recognized media type: {SavePath} ({Size} bytes)",
                savePath, size);
            return DownloadResult.Failed($"Small file ({size} bytes) is not a recognized media type");
        }

        return null;
    }

    private static string ResolveSavePath(string path)
    {
        var expandedFilePath = path.StartsWith('~')
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), path[1..])
            : path;
        return Path.GetFullPath(expandedFilePath);
    }

    private async Task<DownloadStatus> WriteToFile(HttpResponseMessage response, string path, long resumeFrom,
                                                    DownloadContext context, CancellationToken cancellationToken)
    {
        var idleTimeout = TimeSpan.FromSeconds(30);
        var savePath = ResolveSavePath(path);
        try
        {
            return await BufferedWrite(response, savePath, idleTimeout, resumeFrom, context, cancellationToken);
        }
        catch (HttpRequestException)
        {
            context.Logger.Warning("Connection Reset, Retrying...");
            await Task.Delay(Configuration.Config.Instance.GetRetryDelay(), cancellationToken);
            return DownloadStatus.ConnectionReset;
        }
    }

    private async Task<DownloadStatus> BufferedWrite(HttpResponseMessage response, string savePath,
                                                      TimeSpan idleTimeout, long resumeFrom, DownloadContext context,
                                                      CancellationToken cancellationToken)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using var fileStream = new FileStream(savePath,
            resumeFrom > 0 ? FileMode.Append : FileMode.Create,
            FileAccess.Write,
            FileShare.None);
        var buffer = new byte[DownloadBufferSize];
        var totalSize = 0L;
        var lastActivity = DateTime.UtcNow;

        try
        {
            int bytesRead;
            while ((bytesRead = await stream.ReadAsync(buffer, cancellationToken)) > 0)
            {
                totalSize += bytesRead;
                await fileStream.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken);

                if (DateTime.UtcNow - lastActivity > idleTimeout)
                {
                    context.Logger.Warning("Download timed out due to inactivity.");
                    throw new DownloadTimeoutException(totalSize, "No data received for too long.");
                }

                lastActivity = DateTime.UtcNow;
            }
        }
        catch (IOException e)
        {
            if (IsForcedDisconnect(e))
            {
                return DownloadStatus.ForcedDisconnect;
            }

            if (e.Message.StartsWith("The response ended prematurely"))
            {
                context.Logger.Warning("Download response ended prematurely.");
                throw new DownloadTimeoutException(totalSize, e.Message, e);
            }

            if (e.Message.StartsWith("Received an unexpected EOF or 0 bytes from the transport stream"))
            {
                context.Logger.Warning("Received unexpected EOF from transport stream.");
                throw new DownloadTimeoutException(totalSize, e.Message, e);
            }

            if (DiskSpaceUtility.IsDiskFull(e))
            {
                // Not a per-file failure: nothing more can be saved, so let the rip stop instead of failing every file
                throw;
            }

            context.Logger.Error("An IO error occured: {SavePath} - Reason: {Reason}", savePath, e.Message);
            return DownloadStatus.Failed;
        }

        return DownloadStatus.Ok;
    }

    private static readonly HashSet<HttpStatusCode> KnownStatusCodes =
    [
        HttpStatusCode.NotFound,
        HttpStatusCode.Unauthorized,
        HttpStatusCode.Forbidden,
        HttpStatusCode.BadGateway,
        HttpStatusCode.InternalServerError,
    ];

    private async Task<DownloadResult> HandleUnsuccessfulStatusCode(HttpResponseMessage response, string url,
        FileLink link, bool generatingManually, DownloadContext context, CancellationToken cancellationToken)
    {
        context.Logger.Warning("<Response {ResponseStatusCode}>", response.StatusCode);
        await Task.Delay(500, cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            if (generatingManually)
            {
                throw new WrongExtensionException();
            }
        }

        var handler = context.ErrorHandlers.FirstOrDefault(h => h.AppliesTo(response.StatusCode, url, link, context));
        if (handler is not null)
        {
            return await handler.HandleAsync(response, url, link, generatingManually, context, cancellationToken);
        }

        // User-defined rules only apply when no site-specific handler took the response
        var skipRule = Configuration.Config.Instance.SkipRules
                                    .FirstOrDefault(r => r.IsMatch(response.StatusCode, url, context.SiteName));
        if (skipRule is not null)
        {
            context.Logger.Information("Skipping {URL} (skip rule '{RuleName}')", url, skipRule.Name);
            return DownloadResult.SkipNotAFailure($"Status code {response.StatusCode} matched skip rule '{skipRule.Name}'");
        }

        if (!KnownStatusCodes.Contains(response.StatusCode))
        {
            context.Logger.Warning("Unhandled status code: {ResponseStatusCode}", response.StatusCode);
        }

        var reason = $"Status code: {response.StatusCode}";
        return response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone
            ? DownloadResult.NotFound(reason)
            : DownloadResult.Failed(reason);
    }
}