using System.Net;
using System.Net.Sockets;
using NicheImageRipper.Sdk.Common.ExtensionMethods;
using NicheImageRipper.Sdk.Configuration;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Exceptions;
using NicheImageRipper.Sdk.FileDownloading;
using NicheImageRipper.Sdk.Utility;
using SteamKit2;

namespace NicheImageRipper.SiteModules.Modules.SteamCommunity;

public sealed class SteamCommunityDownloadStrategy : IFileDownloadStrategy
{
    private static GeneralConfig Config => Sdk.Configuration.Config.Instance;

    public IEnumerable<LinkInfo> HandlesLinkInfo => [SteamCommunityLinkInfo.SteamCommunity];
    public bool SupportsPostProcessing => false;

    public async Task<DownloadResult> DownloadAsync(FileLink link, string imagePath, DownloadContext context,
                                                    CancellationToken cancellationToken = default)
    {
        var destinationFolder = Path.GetDirectoryName(imagePath)!;
        Directory.CreateDirectory(destinationFolder);
        var ids = link.Url.Split('/')[^1].Split('|');
        var fileId = ids[1];
        var credentials = Config.GetSiteConfig(SteamCommunityParser.ParserName)?.Login;
        var (username, password) = credentials.Deconstruct();
        var client = SteamCommunityParser.SteamApiClient;
        if (username.IsNullOrEmpty() || password.IsNullOrEmpty())
        {
            throw new RipperException(
                "Steam credentials are not set. Please add your Steam username and password to the config file.");
        }

        try
        {
            await SteamCommunityParser.LoginAsync(username, password, cancellationToken);
            await client.DownloadWorkshopFileAsync(ulong.Parse(fileId), destinationFolder, cancellationToken);
        }
        catch (SteamKitWebRequestException e) when (e.StatusCode == HttpStatusCode.ServiceUnavailable)
        {
            context.Logger.Warning(e, "Steam Community is currently unavailable (503), retrying...");
            await Task.Delay(2500, cancellationToken);
            return DownloadResult.Failed("Steam Community unavailable (503)");
        }
        catch (AsyncJobFailedException e)
        {
            // The client has already started reconnecting; the next LoginAsync waits for it
            context.Logger.Warning(e, "Failed to download Steam Community file, retrying...");
            return DownloadResult.Failed("AsyncJobFailedException");
        }
        catch (HttpRequestException e) when (e.InnerException is IOException { InnerException: SocketException } ex)
        {
            context.Logger.Warning(ex, "Network error while trying to download Steam Community: {Url}", link.Url);
            return DownloadResult.Failed("Network error");
        }
        catch (RipperException e) when (!e.Retryable)
        {
            // e.g. Steam is throttling logons: every other file would fail the same way, so stop the rip
            throw;
        }
        // A full disk isn't a per-file failure: let it through so the ripper stops instead of failing every file
        catch (Exception e) when (!DiskSpaceUtility.IsDiskFull(e))
        {
            context.Logger.Error(e, "Failed to download Steam Community file");
            return DownloadResult.Failed("Failed to download Steam Community file");
        }

        return DownloadResult.Success();
    }
}