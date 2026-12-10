using NicheImageRipper.Core.DataStructures;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.FileDownloading;

namespace NicheImageRipper.Core.FileDownloading;

/// <summary>
///     What <see cref="NicheImageRipper"/> needs from a <see cref="FileRipper"/>, so tests can run the rip scheduler
///     without a browser or network.
/// </summary>
internal interface IUrlRipper : IDisposable
{
    /// <inheritdoc cref="FileRipper.FolderInfo"/>
    RipInfo FolderInfo { get; }

    /// <inheritdoc cref="FileRipper.NoNewItems"/>
    bool NoNewItems { get; }

    /// <inheritdoc cref="FileRipper.Failures"/>
    IReadOnlyCollection<FailedUrlEntry> Failures { get; }

    /// <inheritdoc cref="FileRipper.CurrentIndex"/>
    int CurrentIndex { get; }

    /// <inheritdoc cref="FileRipper.Paused"/>
    bool Paused { get; set; }

    /// <inheritdoc cref="FileRipper.LastRipFinished"/>
    bool LastRipFinished { get; }

    /// <inheritdoc cref="FileRipper.CleanStartUrl"/>
    string? CleanStartUrl { get; set; }

    /// <inheritdoc cref="FileRipper.OnProgressChanged"/>
    event FileRipper.ProgressChangedHandler? OnProgressChanged;

    /// <inheritdoc cref="FileRipper.Rip"/>
    Task Rip(string url, CancellationToken cancellationToken = default);

    /// <inheritdoc cref="FileRipper.GetCurrentRipFiles"/>
    CurrentRipFiles GetCurrentRipFiles();

    /// <inheritdoc cref="FileRipper.SkipCurrentFile"/>
    Task<bool> SkipCurrentFile(CancellationToken cancellationToken = default);

    /// <inheritdoc cref="FileRipper.SaveCurrentRipPosition"/>
    Task SaveCurrentRipPosition(CancellationToken cancellationToken = default);
}
