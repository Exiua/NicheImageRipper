using NicheImageRipper.Core.DataStructures;
using NicheImageRipper.Core.History;
using NicheImageRipper.Sdk.Configuration;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Service.Models.Responses;
using Config = NicheImageRipper.Service.Models.Configs.Config;

namespace NicheImageRipper.Service.Singletons;

public interface INicheImageRipperSingleton
{
    public event Action? QueueUpdated;
    /// <summary>Progress summed over every rip in progress.</summary>
    public event Action<int, int>? ProgressChanged;
    /// <summary>Progress of one rip: its URL, files done, and files to download.</summary>
    public event Action<string, int, int>? RipProgressChanged;
    /// <summary>Raised after a finished rip has been added to the history.</summary>
    public event Action? HistoryUpdated;

    public string[] GetQueueSnapshot();
    /// <summary>The URL being ripped, or the one that started first when several are; null when idle.</summary>
    public string? GetCurrentUrl();
    /// <summary>The URLs being ripped with their progress, in the order they started.</summary>
    public ActiveRipsResponse GetActiveRips();
    /// <summary>
    ///     The files <paramref name="url"/>'s rip will download, or those of the last rip if it errored or was
    ///     interrupted. Defaults to the rip that started first.
    /// </summary>
    public CurrentRipFiles GetCurrentRipFiles(string? url = null);
    public string? SaveQueueToFileAndClear();
    /// <inheritdoc cref="Core.NicheImageRipper.QueueUrlsFromEmptyDirectories"/>
    public List<string> QueueUrlsFromEmptyDirectories();
    public RejectedUrlsInfo Queue(string urls);
    public void ForceQueue(string urls);
    public void Dequeue(string[] urls);
    public bool Rip();
    public bool IsRipping { get; }
    public bool Paused { get; }
    public bool Pause();
    public bool Resume();
    /// <summary>
    ///     Skips the file downloading in <paramref name="url"/>'s rip, or the one a failed download stopped the last rip
    ///     at. Defaults to the rip that started first.
    /// </summary>
    public Task<bool> SkipCurrentFile(string? url = null, CancellationToken cancellationToken = default);
    /// <inheritdoc cref="Core.NicheImageRipper.RestartRip"/>
    public bool RestartRip(string url, bool cleanStart = false);
    public IEnumerable<HistoryEntry> GetHistory(int start, int offset, HistoryFilter? filter = null);
    public int GetHistoryCount();
    public GeneralConfig GetConfig();
    /// <summary>Applies the non-null settings in <paramref name="config"/> and saves them.</summary>
    public void UpdateConfig(Config config);
    public List<string> GetSiteNames();
    /// <summary>The update strategies of every updatable parser, keyed by parser name.</summary>
    public Dictionary<string, GalleryUpdateSupport> GetGalleryUpdateSupport();
    /// <summary>The custom settings schema of every parser that declares one, keyed by parser name.</summary>
    public Dictionary<string, SiteSettingsSchema> GetSiteSettingsSchemas();
    public Version GetVersion();
    public Task<UpdateCheckResponse> CheckForUpdate(CancellationToken cancellationToken = default);
    public void ClearCache();
    public Task Save(CancellationToken cancellationToken = default);
    public void LoadUrls(List<string> urls);

    /// <summary>Cancels a rip in progress, waits for it to stop, and saves the queue, rip position and settings.</summary>
    public Task StopAsync(CancellationToken cancellationToken = default);
}