namespace NicheImageRipper.Sdk.Configuration;

/// <summary>Where the ffmpeg used for HLS downloads (and handed to yt-dlp) comes from.</summary>
public enum FfmpegSource
{
    /// <summary>
    ///     Not decided yet: use ffmpeg from PATH if there is one, otherwise download it. The first time this resolves
    ///     the choice is saved as <see cref="System"/> or <see cref="Download"/>.
    /// </summary>
    Auto,

    /// <summary>
    ///     An ffmpeg already installed: <see cref="GeneralConfig.FfmpegPath"/> if set, otherwise the one on PATH.
    ///     Never downloads.
    /// </summary>
    System,

    /// <summary>A copy the app downloads into its data folder (<c>tools/ffmpeg</c>) and keeps to itself.</summary>
    Download,
}
