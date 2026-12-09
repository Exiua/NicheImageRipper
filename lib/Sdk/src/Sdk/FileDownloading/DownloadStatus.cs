namespace NicheImageRipper.Sdk.FileDownloading;

public enum DownloadStatus
{
    None,
    Ok,
    ConnectionReset,
    Failed,

    /// <summary>The server forcibly closed the connection mid-download, which some sites do instead of answering 429.</summary>
    ForcedDisconnect,
}