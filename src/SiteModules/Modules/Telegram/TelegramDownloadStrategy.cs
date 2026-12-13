using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.FileDownloading;
using TL;

namespace NicheImageRipper.SiteModules.Modules.Telegram;

/// <summary>
///     Downloads a message's media through the logged-in client. Each link is a message link; the media comes from the
///     parse when it's cached, otherwise (and whenever its file reference has expired) from fetching the message again.
///     Writes to <c>.part</c> first, so an interrupted download never looks finished.
/// </summary>
public sealed class TelegramDownloadStrategy : IFileDownloadStrategy
{
    private static int MaxAttempts => NicheImageRipper.Sdk.Configuration.Config.Instance.GetMaxAttempts();

    // FLOOD_WAITs longer than this fail the file instead of holding up the rip
    private static readonly TimeSpan MaxFloodWait = TimeSpan.FromMinutes(15);

    public IEnumerable<LinkInfo> HandlesLinkInfo => [TelegramLinkInfo.Telegram];

    public async Task<DownloadResult> DownloadAsync(FileLink link, string imagePath, DownloadContext context,
                                                    CancellationToken cancellationToken = default)
    {
        if (!TelegramLink.TryParse(link.Url, out var messageLink) || messageLink.MessageId is null)
        {
            return DownloadResult.Failed($"Not a Telegram message link: {link.Url}", FailureKind.Unsupported);
        }

        var refresh = false;
        for (var attempt = 1; ; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var media = await TelegramClientProvider.GetMediaAsync(messageLink, refresh, cancellationToken);
                if (media is null)
                {
                    return DownloadResult.NotFound("Telegram message was deleted or no longer has media");
                }

                await DownloadOnceAsync(media, imagePath, cancellationToken);
                return DownloadResult.Success();
            }
            catch (RpcException e) when (attempt < MaxAttempts && RetryDelay(e) is { } delay)
            {
                // A fresh file reference comes with the message, so fetch it again for the retry
                refresh = true;
                context.Logger.Warning("Telegram download failed ({Error}), retrying in {Delay}s: {Url}", e.Message,
                    delay.TotalSeconds, link.Url);
                await Task.Delay(delay, cancellationToken);
            }
            catch (IOException e) when (attempt < MaxAttempts)
            {
                refresh = true;
                var delay = TimeSpan.FromSeconds(5 * Math.Pow(2, attempt - 1));
                context.Logger.Warning("Telegram download failed ({Error}), retrying in {Delay}s: {Url}", e.Message,
                    delay.TotalSeconds, link.Url);
                await Task.Delay(delay, cancellationToken);
            }
            catch (RpcException e)
            {
                context.Logger.Error("Telegram download failed ({Code}: {Error}): {Url}", e.Code, e.Message, link.Url);
                return e.Message is "CHANNEL_PRIVATE" or "CHANNEL_INVALID" or "MSG_ID_INVALID"
                    ? DownloadResult.NotFound($"Telegram message is no longer accessible: {e.Message}")
                    : DownloadResult.Failed($"Telegram download failed: {e.Message}");
            }
        }
    }

    private static async Task DownloadOnceAsync(TelegramMedia media, string imagePath,
                                                CancellationToken cancellationToken)
    {
        var client = await TelegramClientProvider.GetClientAsync(cancellationToken);
        Directory.CreateDirectory(Path.GetDirectoryName(imagePath)!);
        var partPath = imagePath + ".part";
        try
        {
            await using (var stream = File.Create(partPath))
            {
                // The client can't be cancelled, but stops if the progress callback throws
                WTelegram.Client.ProgressCallback progress = (_, _) => cancellationToken.ThrowIfCancellationRequested();
                switch (media.File)
                {
                    case Document document:
                        await client.DownloadFileAsync(document, stream, (PhotoSizeBase?)null, progress);
                        break;
                    case Photo photo:
                        await client.DownloadFileAsync(photo, stream, (PhotoSizeBase?)null, progress);
                        break;
                    default:
                        throw new InvalidOperationException($"Unexpected Telegram media {media.File.GetType().Name}");
                }
            }

            File.Move(partPath, imagePath, overwrite: true);
        }
        finally
        {
            File.Delete(partPath);
        }
    }

    /// <summary>How long to wait before retrying after <paramref name="e"/>, or null if retrying won't help.</summary>
    private static TimeSpan? RetryDelay(RpcException e)
    {
        return e switch
        {
            { Message: "FILE_REFERENCE_EXPIRED" } => TimeSpan.Zero,
            { Code: 420 } when TimeSpan.FromSeconds(e.X) <= MaxFloodWait => TimeSpan.FromSeconds(e.X + 1),
            { Code: -503 or 500 } => TimeSpan.FromSeconds(5),
            _ => null,
        };
    }
}
