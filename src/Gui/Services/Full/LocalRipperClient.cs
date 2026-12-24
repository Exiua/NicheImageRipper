using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NicheImageRipper.Core.DataStructures;
using NicheImageRipper.Core.Enums;
using NicheImageRipper.Core.History;
using NicheImageRipper.Core.Utility;
using NicheImageRipper.Sdk.Utility;
using NicheImageRipper.Service.Models.Responses;
using Serilog;

namespace NicheImageRipper.Gui.Services.Full;

public class LocalRipperClient : IRipperClient
{
    private static readonly ILogger Log = Serilog.Log.ForContext<LocalRipperClient>();
    
    private readonly NicheImageRipper.Core.NicheImageRipper _ripper;
    public bool Connected => true;

    private bool _disposed;
    public event Action? OnUrlQueueUpdated;
    public event Action<int, int>? OnProgressChanged;
    public event Action<string, int, int>? OnRipProgressChanged;
    public event Action? OnHistoryUpdated;
    public event Action<RipStopReason>? OnRipStopped;
    public event Action? OnQueueCompleted;

    static LocalRipperClient()
    {
        #if DEBUG
        var supportedUrls = Core.NicheImageRipper.GetSupportedSites();
        Log.Debug("Supported sites:");
        foreach (var url in supportedUrls)
        {
            Log.Debug(" - {Url}", url);
        }
        #endif
    }

    public LocalRipperClient()
    {
        _ripper = new NicheImageRipper.Core.NicheImageRipper();
        _ripper.OnUrlQueueUpdated += () => OnUrlQueueUpdated?.Invoke();
        _ripper.OnProgressChanged += (downloaded, total) => OnProgressChanged?.Invoke(downloaded, total);
        _ripper.OnRipProgressChanged += (url, downloaded, total) => OnRipProgressChanged?.Invoke(url, downloaded, total);
        _ripper.OnHistoryUpdated += () => OnHistoryUpdated?.Invoke();
    }

    public async Task<bool> Rip(CancellationToken cancellationToken = default)
    {
        var stopReason = await _ripper.Rip(cancellationToken);
        switch (stopReason)
        {
            case RipStopReason.QueueFinished:
                OnQueueCompleted?.Invoke();
                break;
            case RipStopReason.OutOfDiskSpace:
                OnRipStopped?.Invoke(stopReason);
                break;
        }

        return stopReason == RipStopReason.QueueFinished;
    }

    public Task<bool> Resume(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(_ripper.Resume());
    }

    public Task<bool> Pause(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(_ripper.Pause());
    }

    public Task<bool> SkipCurrentFile(string? url = null, CancellationToken cancellationToken = default)
    {
        return _ripper.SkipCurrentFile(url, cancellationToken);
    }

    public Task<bool> RestartRip(string url, bool cleanStart = false, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(_ripper.RestartRip(url, cleanStart));
    }

    public Task<IEnumerable<string>> GetUrlQueue(CancellationToken cancellationToken = default)
    {
        return Task.FromResult<IEnumerable<string>>(_ripper.GetUrlQueueSnapshot());
    }

    public Task<int> GetUrlQueueCount(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(_ripper.UrlQueue.Count);
    }

    public Task<string?> GetCurrentUrl(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(_ripper.CurrentUrl);
    }

    public Task<IReadOnlyList<ActiveRipInfo>> GetActiveRips(CancellationToken cancellationToken = default)
    {
        return Task.FromResult<IReadOnlyList<ActiveRipInfo>>(_ripper.GetActiveRips());
    }

    public Task<CurrentRipFiles> GetCurrentRipFiles(string? url = null, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(_ripper.GetCurrentRipFiles(url));
    }

    public Task<RejectedUrlsInfo> QueueUrls(string url, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(_ripper.QueueUrls(url));
    }

    public Task DequeueUrls(IEnumerable<string> url, CancellationToken cancellationToken = default)
    {
        _ripper.DequeueUrls(url);
        return Task.CompletedTask;
    }

    public Task ForceQueueUrl(string url, CancellationToken cancellationToken = default)
    {
        _ripper.ForceQueueUrls(url);
        return Task.CompletedTask;
    }

    public Task RequeueUrls(RejectedUrlsInfo rejectedUrls, CancellationToken cancellationToken = default)
    {
        _ripper.RequeueUrls(rejectedUrls);
        return Task.CompletedTask;
    }

    public Task LoadUrlFile(string path, CancellationToken cancellationToken = default)
    {
        _ripper.LoadUrlsFromFile(path);
        return Task.CompletedTask;
    }

    public Task<string?> SaveQueueToFileAndClear(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(_ripper.SaveQueueToFileAndClear());
    }

    public Task<List<string>> QueueUrlsFromEmptyDirectories(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(_ripper.QueueUrlsFromEmptyDirectories());
    }

    public Task SaveData(CancellationToken cancellationToken = default)
    {
        return _ripper.SaveData(cancellationToken: cancellationToken);
    }

    public Task<Version> GetCoreVersion(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(NicheImageRipper.Core.NicheImageRipper.Version);
    }

    public async Task<UpdateCheckResponse> CheckForUpdate(CancellationToken cancellationToken = default)
    {
        var isLatest = await _ripper.IsLatestVersion(cancellationToken);
        var latestVersion = isLatest is null ? null : await _ripper.GetLatestVersionAsync(cancellationToken);
        return new UpdateCheckResponse(NicheImageRipper.Core.NicheImageRipper.Version, latestVersion, isLatest);
    }

    public Task<List<HistoryEntry>> GetHistoryPage(int start, int offset, HistoryFilter? filter = null,
                                                   CancellationToken cancellationToken = default)
    {
        return Task.FromResult(NicheImageRipper.Core.NicheImageRipper.GetHistoryPage(start, offset, filter));
    }

    public Task ClearCache(CancellationToken cancellationToken = default)
    {
        NicheImageRipper.Core.NicheImageRipper.ClearCache();
        return Task.CompletedTask;
    }

    public Task<int> GetHistoryCount(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(NicheImageRipper.Core.NicheImageRipper.GetHistoryCount());
    }

    public Task SkipCurrentEntry(CancellationToken cancellationToken = default)
    {
        return _ripper.SkipEntry(cancellationToken: cancellationToken);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _ripper.Dispose();
        GC.SuppressFinalize(this);
    }
}