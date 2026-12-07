using NicheImageRipper.Sdk.DataStructures;

namespace NicheImageRipper.Sdk.FileDownloading;

/// <summary>
///     Overrides <see cref="GenericHttpDownloadStrategy.DefaultMinimumFileSize"/> for links it applies to, e.g. a site
///     that serves legitimately tiny images. Files under the floor fail as error pages or placeholder images. The user's
///     <see cref="Configuration.SettingsOverride.MinimumFileSize"/> takes precedence.
/// </summary>
public interface IMinimumFileSizeRule
{
    bool AppliesTo(FileLink link, DownloadContext context);

    /// <summary>
    ///     Smallest acceptable file in bytes; 0 disables the floor. Files under the default floor must still be a
    ///     recognized media type.
    /// </summary>
    long MinimumFileSize { get; }
}
