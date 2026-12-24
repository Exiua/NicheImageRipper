using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NicheImageRipper.Core.DataStructures;
using NicheImageRipper.Core.Enums;
using NicheImageRipper.Core.History;
using NicheImageRipper.Service.Models.Responses;

namespace NicheImageRipper.Gui.Services;

public interface IRipperClient : IAsyncInitialization, IDisposable
{
    public event Action? OnUrlQueueUpdated;
    /// <summary>Progress summed over every rip in progress.</summary>
    public event Action<int, int>? OnProgressChanged;

    /// <summary>Progress of one rip: its URL, files done, and files to download.</summary>
    public event Action<string, int, int>? OnRipProgressChanged;

    /// <summary>Raised after a finished rip has been added to the history.</summary>
    public event Action? OnHistoryUpdated;

    /// <summary>
    ///     Raised when ripping stops before the queue is finished (e.g. the disk is full). The thin client doesn't
    ///     raise it: the backend reports the stop in the log stream instead.
    /// </summary>
    public event Action<RipStopReason>? OnRipStopped;

    /// <summary>
    ///     Raised when ripping empties the queue, for the GUI to carry out the queue completion action. The thin client
    ///     doesn't raise it: the backend carries the action out itself.
    /// </summary>
    public event Action? OnQueueCompleted;

    public bool Connected { get; }

    public Task<bool> Rip(CancellationToken cancellationToken = default);
    public Task<bool> Resume(CancellationToken cancellationToken = default);
    public Task<bool> Pause(CancellationToken cancellationToken = default);
    /// <summary>
    ///     Skips the file currently downloading in <paramref name="url"/>'s rip, or the one a failed download stopped
    ///     the last rip at, leaving an empty <c>&lt;filename&gt;.skip</c> marker. Defaults to the rip that started
    ///     first.
    /// </summary>
    /// <returns>True if there was a file to skip.</returns>
    public Task<bool> SkipCurrentFile(string? url = null, CancellationToken cancellationToken = default);
    /// <summary>
    ///     Starts <paramref name="url"/>'s failed rip again where it stopped. Works while other rips are still going.
    ///     With <paramref name="cleanStart"/>, rips it from scratch instead: its download folder and saved progress are
    ///     deleted first.
    /// </summary>
    /// <returns>False if no rip of <paramref name="url"/> is waiting for a restart.</returns>
    public Task<bool> RestartRip(string url, bool cleanStart = false, CancellationToken cancellationToken = default);
    public Task<IEnumerable<string>> GetUrlQueue(CancellationToken cancellationToken = default);
    public Task<int> GetUrlQueueCount(CancellationToken cancellationToken = default);
    /// <returns>URL being ripped (the one that started first when several are), or null when idle</returns>
    public Task<string?> GetCurrentUrl(CancellationToken cancellationToken = default);
    /// <returns>The URLs being ripped with their progress, in the order they started</returns>
    public Task<IReadOnlyList<ActiveRipInfo>> GetActiveRips(CancellationToken cancellationToken = default);
    /// <returns>
    ///     The files <paramref name="url"/>'s rip will download, or those of the last rip if it errored or was
    ///     interrupted. Defaults to the rip that started first.
    /// </returns>
    public Task<CurrentRipFiles> GetCurrentRipFiles(string? url = null, CancellationToken cancellationToken = default);
    public Task<RejectedUrlsInfo> QueueUrls(string url, CancellationToken cancellationToken = default);
    public Task DequeueUrls(IEnumerable<string> url, CancellationToken cancellationToken = default);
    public Task ForceQueueUrl(string url, CancellationToken cancellationToken = default);
    public Task RequeueUrls(RejectedUrlsInfo rejectedUrls, CancellationToken cancellationToken = default);
    public Task LoadUrlFile(string path, CancellationToken cancellationToken = default);
    /// <summary>Saves the queue to a new unfinished-rip file, clears the queue, and starts a fresh unfinished file.</summary>
    /// <returns>Path of the saved file (on the backend for the thin client), or null if the queue was empty</returns>
    public Task<string?> SaveQueueToFileAndClear(CancellationToken cancellationToken = default);
    /// <summary>Queues the history URL of every empty folder in the save path (the backend's, for the thin client).</summary>
    /// <returns>The URLs that were queued</returns>
    public Task<List<string>> QueueUrlsFromEmptyDirectories(CancellationToken cancellationToken = default);
    public Task SaveData(CancellationToken cancellationToken = default);
    public Task<Version> GetCoreVersion(CancellationToken cancellationToken = default);
    public Task<UpdateCheckResponse> CheckForUpdate(CancellationToken cancellationToken = default);
    public Task<List<HistoryEntry>> GetHistoryPage(int start, int offset, HistoryFilter? filter = null, CancellationToken cancellationToken = default);
    public Task ClearCache(CancellationToken cancellationToken = default);
    public Task<int> GetHistoryCount(CancellationToken cancellationToken = default);
    public Task SkipCurrentEntry(CancellationToken cancellationToken = default);
}