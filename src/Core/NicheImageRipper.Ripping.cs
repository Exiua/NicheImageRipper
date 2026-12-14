using System.Runtime.ExceptionServices;
using NicheImageRipper.Core.DataStructures;
using NicheImageRipper.Core.Driver;
using NicheImageRipper.Core.Enums;
using NicheImageRipper.Core.ExtensionMethods;
using NicheImageRipper.Core.FileDownloading;
using NicheImageRipper.Core.Logging;
using NicheImageRipper.Core.SiteParsing;
using NicheImageRipper.Sdk.Common.ExtensionMethods;
using NicheImageRipper.Sdk.Exceptions;
using NicheImageRipper.Sdk.FileDownloading;
using NicheImageRipper.Sdk.Utility;
using OpenQA.Selenium;
using UrlUtility = NicheImageRipper.Core.Utility.UrlUtility;

namespace NicheImageRipper.Core;

// The rip loop: runs up to MaxConcurrentRips queued URLs at once, never two of the same site
public partial class NicheImageRipper
{
    /// <summary>A URL being ripped and the ripper ripping it.</summary>
    private sealed class RipSlot(string url, object siteKey, IUrlRipper ripper, int worker)
    {
        public string Url { get; } = url;

        /// <summary>Which worker runs it, from 1 to the rip capacity; logs are tagged with it.</summary>
        public int Worker { get; } = worker;

        /// <inheritdoc cref="RipLogContext.Push"/>
        public IDisposable PushLogContext() => RipLogContext.Push(Worker, Url);

        /// <summary>What makes two URLs the same site: the parser type, or the URL itself if it has no parser.</summary>
        public object SiteKey { get; } = siteKey;

        public IUrlRipper Ripper { get; } = ripper;

        /// <summary>Whether the rip hasn't finished, so <see cref="SaveData"/> should save where it got to.</summary>
        public bool Interrupted { get; set; } = true;

        public FileRipper.ProgressChangedHandler? ProgressHandler { get; set; }

        // Guarded by _ripsLock
        public int ProgressCurrent { get; set; }
        public int ProgressTotal { get; set; }
    }

    /// <summary>How many URLs can rip at once. Takes effect when the next <see cref="Rip"/> starts.</summary>
    public static int MaxConcurrentRips
    {
        get => Config.MaxConcurrentRips;
        set => Config.MaxConcurrentRips = value;
    }

    // Guards everything below that the rip loop shares with callers on other threads
    private readonly Lock _ripsLock = new();

    // In the order they started
    private readonly List<RipSlot> _activeRips = [];

    // Rippers kept between rips, so their browsers stay open; at most _ripperCapacity exist
    private readonly List<IUrlRipper> _idleRippers = [];

    // The ripper of the most recent rip that didn't finish, whose files stay viewable once idle
    private IUrlRipper? _stoppedRipper;

    // Whether any ripper has been created, which is when pausing starts meaning something
    private bool _hasRipped;
    private bool _paused;
    private WebDriverPool? _webDriverPool;
    private int _ripperCapacity;

    // Handed to the ripper that takes this URL, then cleared
    private string? _cleanStartUrl;

    private readonly Dictionary<string, object> _siteKeys = [];

    private int _ripping;

    // Completed (and replaced) whenever URLs are queued, so the rip loop can start them without waiting for a rip to end
    private TaskCompletionSource _queueChanged = NewSignal();

    /// <summary>Makes the rippers; tests swap in fakes. Defaults to a <see cref="FileRipper"/> on the driver pool.</summary>
    internal Func<IUrlRipper>? RipperFactory { get; set; }

    /// <summary>Tells which site a URL is; tests swap it out. Defaults to its parser type.</summary>
    internal Func<string, object>? SiteKeyResolver { get; set; }

    public event Action<int, int>? OnProgressChanged;

    /// <summary>Progress of one rip: its URL, files done, and files to download.</summary>
    public event Action<string, int, int>? OnRipProgressChanged;

    /// <summary>Whether <see cref="Rip"/> is running.</summary>
    public bool IsRipping => Volatile.Read(ref _ripping) != 0;

    /// <summary>The URL being ripped that started first, or null when idle.</summary>
    public string? CurrentUrl
    {
        get
        {
            lock (_ripsLock)
            {
                return _activeRips.Count == 0 ? null : _activeRips[0].Url;
            }
        }
    }

    /// <summary>The URLs being ripped, in the order they started.</summary>
    public List<string> ActiveUrls
    {
        get
        {
            lock (_ripsLock)
            {
                return _activeRips.Select(r => r.Url).ToList();
            }
        }
    }

    /// <summary>The URLs being ripped with their progress, in the order they started.</summary>
    public List<ActiveRipInfo> GetActiveRips()
    {
        lock (_ripsLock)
        {
            return _activeRips.Select(r => new ActiveRipInfo(r.Url, r.ProgressCurrent, r.ProgressTotal, r.Worker))
                              .ToList();
        }
    }

    /// <summary>Whether any rip in progress hasn't finished, so <see cref="SaveData"/> has a position to save.</summary>
    public bool Interrupted
    {
        get
        {
            lock (_ripsLock)
            {
                return _activeRips.Any(r => r.Interrupted);
            }
        }
    }

    public bool Paused
    {
        get
        {
            lock (_ripsLock)
            {
                return _paused;
            }
        }
    }

    /// <summary>Resumes every rip, and lets the next ones start unpaused.</summary>
    /// <returns>False if nothing has been ripped yet.</returns>
    public bool Resume() => SetPaused(false);

    /// <summary>Pauses every rip, and the ones that start while paused.</summary>
    /// <returns>False if nothing has been ripped yet.</returns>
    public bool Pause() => SetPaused(true);

    private bool SetPaused(bool paused)
    {
        lock (_ripsLock)
        {
            if (!_hasRipped)
            {
                return false;
            }

            _paused = paused;
            foreach (var ripper in _activeRips.Select(r => r.Ripper).Concat(_idleRippers))
            {
                ripper.Paused = paused;
            }

            return true;
        }
    }

    /// <summary>
    ///     Skips the file currently downloading in <paramref name="url"/>'s rip, or the one a failed download stopped
    ///     the last rip at, leaving an empty <c>&lt;filename&gt;.skip</c> marker. Defaults to the rip that started first.
    /// </summary>
    /// <returns>True if there was a file to skip.</returns>
    public async Task<bool> SkipCurrentFile(string? url = null, CancellationToken cancellationToken = default)
    {
        var (rip, stopped) = FindRip(url);
        var ripper = rip?.Ripper ?? stopped;
        return ripper is not null && await ripper.SkipCurrentFile(cancellationToken);
    }

    /// <inheritdoc cref="SkipCurrentFile(string?, CancellationToken)"/>
    public Task<bool> SkipCurrentFile(CancellationToken cancellationToken) => SkipCurrentFile(null, cancellationToken);

    /// <summary>
    ///     The files <paramref name="url"/>'s rip will download, or those of the last rip if it errored or was
    ///     interrupted. Defaults to the rip that started first. Empty when there's no such rip, or while the URL is
    ///     still being parsed.
    /// </summary>
    public CurrentRipFiles GetCurrentRipFiles(string? url = null)
    {
        var (rip, stopped) = FindRip(url);
        if (rip is not null)
        {
            // Report the URL even before it's parsed, so the window can tell parsing apart from idle
            return rip.Ripper.GetCurrentRipFiles() with { Url = rip.Url, Stopped = false };
        }

        return stopped?.GetCurrentRipFiles() ?? CurrentRipFiles.Empty;
    }

    /// <summary>
    ///     The rip of <paramref name="url"/> (the first rip if null), or failing that the ripper of the last rip that
    ///     didn't finish, if it was of that URL.
    /// </summary>
    private (RipSlot? Rip, IUrlRipper? Stopped) FindRip(string? url)
    {
        IUrlRipper? stopped;
        lock (_ripsLock)
        {
            var rip = url is null ? _activeRips.FirstOrDefault() : _activeRips.Find(r => r.Url == url);
            if (rip is not null)
            {
                return (rip, null);
            }

            stopped = _stoppedRipper;
        }

        if (stopped is null || stopped.LastRipFinished)
        {
            return (null, null);
        }

        return url is null || stopped.GetCurrentRipFiles().Url == url ? (null, stopped) : (null, null);
    }

    /// <summary>
    ///     Rips queued URLs until the queue is empty, up to <see cref="MaxConcurrentRips"/> at once but never two of the
    ///     same site. URLs queued while it runs are picked up straight away. If a URL fails, no more rips start and the
    ///     ones running are left to finish before the failure is rethrown. If the disk fills up, the running rips are
    ///     cancelled. Returns <see cref="RipStopReason.NothingToRip"/> if the queue was already empty.
    /// </summary>
    /// <exception cref="InvalidOperationException">A rip is already running.</exception>
    public async Task<RipStopReason> Rip(CancellationToken cancellationToken = default)
    {
        if (Interlocked.Exchange(ref _ripping, 1) != 0)
        {
            throw new InvalidOperationException("Already ripping");
        }

        try
        {
            using var stopRips = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var running = new Dictionary<Task<RipUrlResult>, RipSlot>();
            ExceptionDispatchInfo? failure = null;
            var outOfDiskSpace = false;
            var anyStarted = false;

            PrepareRippers();
            Logger.Debug("Starting rip");
            while (true)
            {
                // Taken before reading the queue, so a URL queued after the read still wakes the loop
                var queueChanged = Volatile.Read(ref _queueChanged).Task;
                if (failure is null && !outOfDiskSpace)
                {
                    try
                    {
                        foreach (var slot in StartRips())
                        {
                            running.Add(Task.Run(() => RipUrl(slot, stopRips.Token), CancellationToken.None), slot);
                            anyStarted = true;
                        }
                    }
                    catch (Exception e)
                    {
                        failure = ExceptionDispatchInfo.Capture(e);
                    }
                }

                if (running.Count == 0)
                {
                    break;
                }

                var finished = await Task.WhenAny(running.Keys.Append(queueChanged));
                if (finished == queueChanged)
                {
                    continue;
                }

                var task = (Task<RipUrlResult>)finished;
                var finishedSlot = running[task];
                running.Remove(task);
                // What's logged while wrapping the rip up belongs to its worker too
                using var logContext = finishedSlot.PushLogContext();
                try
                {
                    var result = await task;
                    if (result.Outcome == RipUrlOutcome.OutOfDiskSpace)
                    {
                        // Every other rip would fail the same way, so stop them rather than fail through the queue
                        outOfDiskSpace = true;
                        await stopRips.CancelAsync();
                    }
                    else
                    {
                        Logger.Debug("Ripped URL: {Url:l}", result.Url);
                        if (!finishedSlot.Ripper.NoNewItems)
                        {
                            UpdateHistory(finishedSlot.Ripper.FolderInfo, result.Url);
                        }
                    }
                }
                catch (Exception e)
                {
                    // Rips cancelled because the disk filled up aren't failures of their own
                    if (!outOfDiskSpace)
                    {
                        failure ??= ExceptionDispatchInfo.Capture(e);
                    }
                }
                finally
                {
                    EndRip(finishedSlot);
                }

                SaveUnfinishedUrlsToDisk(); // Save after each rip to avoid data loss
                OnUrlQueueUpdated?.Invoke();
            }

            if (outOfDiskSpace)
            {
                return RipStopReason.OutOfDiskSpace;
            }

            failure?.Throw();
            return anyStarted ? RipStopReason.QueueFinished : RipStopReason.NothingToRip;
        }
        finally
        {
            Interlocked.Exchange(ref _ripping, 0);
        }
    }

    /// <summary>
    ///     Sizes the ripper pool (and the driver pool behind it) to <see cref="MaxConcurrentRips"/>. Called while
    ///     nothing is ripping, so every ripper is idle.
    /// </summary>
    private void PrepareRippers()
    {
        var capacity = Math.Max(1, MaxConcurrentRips);
        List<IUrlRipper> retired;
        WebDriverPool? retiredPool;
        lock (_ripsLock)
        {
            if (capacity == _ripperCapacity)
            {
                return;
            }

            retired = [.._idleRippers];
            _idleRippers.Clear();
            retiredPool = _webDriverPool;
            _webDriverPool = RipperFactory is null ? new WebDriverPool(capacity) : null;
            _ripperCapacity = capacity;
        }

        Logger.Debug("Ripping up to {Count} URLs at once", capacity);

        // A retired stopped ripper keeps its files viewable; disposing it only releases its driver
        foreach (var ripper in retired)
        {
            DisposeRipper(ripper);
        }

        retiredPool?.Dispose();
    }

    /// <summary>
    ///     Starts as many queued URLs as there's room for, in queue order, skipping URLs already ripping and those of
    ///     sites already ripping.
    /// </summary>
    private List<RipSlot> StartRips()
    {
        var queue = GetUrlQueueSnapshot();
        var started = new List<RipSlot>();
        lock (_ripsLock)
        {
            foreach (var url in queue)
            {
                if (_activeRips.Count >= _ripperCapacity)
                {
                    break;
                }

                if (_activeRips.Any(r => r.Url == url))
                {
                    continue;
                }

                var siteKey = GetSiteKey(url);
                if (_activeRips.Any(r => r.SiteKey.Equals(siteKey)))
                {
                    continue;
                }

                var slot = new RipSlot(url, siteKey, TakeRipper(), FreeWorker());
                slot.ProgressHandler = (current, total) => ReportProgress(slot, current, total);
                slot.Ripper.OnProgressChanged += slot.ProgressHandler;
                slot.Ripper.Paused = _paused;
                if (_cleanStartUrl == url)
                {
                    slot.Ripper.CleanStartUrl = url;
                    _cleanStartUrl = null;
                }

                _activeRips.Add(slot);
                started.Add(slot);
            }
        }

        foreach (var slot in started)
        {
            using (slot.PushLogContext())
            {
                Logger.Information("{Url:l}", slot.Url);
            }
        }

        if (started.Count > 0)
        {
            OnUrlQueueUpdated?.Invoke();
        }

        return started;
    }

    /// <summary>The lowest worker number no rip in progress has. Called under <see cref="_ripsLock"/>.</summary>
    private int FreeWorker()
    {
        var worker = 1;
        while (_activeRips.Any(r => r.Worker == worker))
        {
            worker++;
        }

        return worker;
    }

    /// <summary>An idle ripper, keeping the stopped one's files around if another will do, or a new one.</summary>
    private IUrlRipper TakeRipper()
    {
        var index = _idleRippers.FindLastIndex(r => r != _stoppedRipper);
        if (index < 0)
        {
            index = _idleRippers.Count - 1;
        }

        IUrlRipper ripper;
        if (index >= 0)
        {
            ripper = _idleRippers[index];
            _idleRippers.RemoveAt(index);
        }
        else
        {
            ripper = RipperFactory?.Invoke() ??
                     new FileRipper(_webDriverPool!, FilenameScheme, UnzipProtocol, PostDownloadAction);
            _hasRipped = true;
            Logger.Debug("Ripper created");
        }

        if (ripper == _stoppedRipper)
        {
            _stoppedRipper = null;
        }

        return ripper;
    }

    /// <summary>Hands a finished rip's ripper back to the idle pool.</summary>
    private void EndRip(RipSlot slot)
    {
        slot.Ripper.OnProgressChanged -= slot.ProgressHandler;
        lock (_ripsLock)
        {
            _activeRips.Remove(slot);
            if (!slot.Ripper.LastRipFinished)
            {
                _stoppedRipper = slot.Ripper;
            }

            if (_idleRippers.Count < _ripperCapacity)
            {
                _idleRippers.Add(slot.Ripper);
                return;
            }
        }

        DisposeRipper(slot.Ripper);
    }

    private object GetSiteKey(string url)
    {
        if (SiteKeyResolver is { } resolver)
        {
            return resolver(url);
        }

        if (!_siteKeys.TryGetValue(url, out var key))
        {
            _siteKeys[url] = key = ResolveParserType(url) ?? (object)url;
        }

        return key;
    }

    private void ReportProgress(RipSlot slot, int current, int total)
    {
        int allCurrent;
        int allTotal;
        lock (_ripsLock)
        {
            slot.ProgressCurrent = current;
            slot.ProgressTotal = total;
            allCurrent = _activeRips.Sum(r => r.ProgressCurrent);
            allTotal = _activeRips.Sum(r => r.ProgressTotal);
        }

        OnRipProgressChanged?.Invoke(slot.Url, current, total);
        OnProgressChanged?.Invoke(allCurrent, allTotal);
    }

    private void SignalQueueChanged()
    {
        Interlocked.Exchange(ref _queueChanged, NewSignal()).TrySetResult();
    }

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private Type? ResolveParserType(string url)
    {
        try
        {
            var (siteName, _) = UrlUtility.SiteCheck(url, new Dictionary<string, string>());
            return HtmlParserFactory.ResolveType(siteName);
        }
        catch (RipperException e)
        {
            Logger.Debug(e, "No parser for {Url}", url);
            return null;
        }
    }

    private enum RipUrlOutcome
    {
        Ripped,
        OutOfDiskSpace,
    }

    private readonly record struct RipUrlResult(RipUrlOutcome Outcome, string Url);

    /// <summary>Logs the stop and saves the queue if it still can; the URL being ripped stays queued.</summary>
    private RipUrlResult StopForDiskSpace(string url, Exception exception)
    {
        _lastException = exception;
        Logger.Error(exception, "Not enough disk space while ripping {Url}. Stopping; the queue is kept so you can " +
                                "continue once space is freed.", url);
        try
        {
            SaveUnfinishedUrlsToDisk();
        }
        catch (IOException saveError)
        {
            Logger.Warning("Couldn't save the unfinished URL list either: {Reason}", saveError.Message);
        }

        return new RipUrlResult(RipUrlOutcome.OutOfDiskSpace, url);
    }

    private async Task<RipUrlResult> RipUrl(RipSlot slot, CancellationToken cancellationToken)
    {
        // Flows into everything the rip awaits, so the parse and every download are tagged with the worker
        using var logContext = slot.PushLogContext();
        var url = slot.Url;
        var ripper = slot.Ripper;
        // Read once so a settings change mid-rip can't move the last attempt out from under the loop
        var maxAttempts = Config.GetMaxAttempts();
        try
        {
            for (var retry = 0; retry < maxAttempts; retry++)
            {
                try
                {
                    var start = DateTime.Now;
                    await ripper.Rip(url, cancellationToken);
                    var elapsed = DateTime.Now - start;
                    var elapsedFormatted =
                        $"{elapsed.Hours:D2}:{elapsed.Minutes:D2}:{elapsed.Seconds:D2}.{elapsed.Milliseconds:D3}";
                    Logger.Information("Ripped {Url:l} in {Elapsed:l}", url, elapsedFormatted);
                    FailedUrlLog.RecordAll(ripper.Failures);
                    _lastException = null;
                    break;
                }
                catch (WebDriverException e) when (e.Message.Contains("The HTTP request to the remote WebDriver",
                                                       "timed out") && retry < maxAttempts - 1)
                {
                    Logger.Error("Failed to rip {Url} due to WebDriver timeout. Retrying... ({Retry}/{MaxRetries})", url,
                        retry + 1, maxAttempts);
                    await Task.Delay(10000, cancellationToken);
                }
                // A full disk surfaces as an IOException (possibly wrapped) from whichever code path was writing
                catch (Exception e) when (DiskSpaceUtility.IsDiskFull(e))
                {
                    return StopForDiskSpace(url, e);
                }
                catch (Exception e)
                {
                    if (retry == maxAttempts - 1)
                    {
                        _lastException = e;
                        Logger.Error("Failed to rip {Url} after {MaxRetries} attempts.", url, maxAttempts);
                        if (e is not OperationCanceledException)
                        {
                            RecordRipFailures(url, ripper, e);
                        }

                        SaveUnfinishedUrlsToDisk();
                        throw;
                    }

                    await Task.Delay(Config.GetRetryDelay(), cancellationToken);
                    if (Debugging)
                    {
                        Logger.Error(e, "Failed to rip {Url} on attempt {Retry}.", url, retry);
                        PauseForDebugging();
                    }
                }
            }

            slot.Interrupted = false;
            lock (_urlQueueLock)
            {
                // Remove by value: the user may have dequeued this or other URLs while it was ripping
                UrlQueue.Remove(url);
            }

            return new RipUrlResult(RipUrlOutcome.Ripped, url);
        }
        finally
        {
            // A clean start only applies to this attempt at the URL, not to it being queued again later
            if (ripper.CleanStartUrl == url)
            {
                ripper.CleanStartUrl = null;
            }
        }
    }

    /// <summary>
    ///     Writes what the last attempt at <paramref name="url"/> couldn't parse or download, plus an entry for the
    ///     gallery itself unless its parse failure already is one.
    /// </summary>
    private static void RecordRipFailures(string url, IUrlRipper ripper, Exception exception)
    {
        var failures = ripper.Failures;
        FailedUrlLog.RecordAll(failures);
        if (failures.All(f => f.Stage != FailureStage.Parse))
        {
            FailedUrlLog.Record(FailedUrlEntry.Create(FailureStage.Rip, FailedUrlLog.Classify(exception),
                nameof(FileRipper), url, reason: exception.Message));
        }
    }

    /// <summary>Called after a failed attempt when <see cref="Debugging"/> is on, before retrying.</summary>
    /// <remarks>Does nothing here; an interactive host can override it to wait for the user (e.g. a key press).</remarks>
    protected virtual void PauseForDebugging()
    {
    }

    /// <summary>Saves the queue, where each unfinished rip got to, and the config.</summary>
    public async Task SaveData(CancellationToken cancellationToken = default)
    {
        SaveUnfinishedUrlsToDisk();

        List<IUrlRipper> interrupted;
        lock (_ripsLock)
        {
            interrupted = _activeRips.Where(r => r.Interrupted).Select(r => r.Ripper).ToList();
            if (_stoppedRipper is not null)
            {
                interrupted.Add(_stoppedRipper);
            }
        }

        foreach (var ripper in interrupted.Where(r => r.CurrentIndex > 1))
        {
            await ripper.SaveCurrentRipPosition(cancellationToken);
        }

        Config.SaveConfig();
    }

    private void DisposeRipper(IUrlRipper ripper)
    {
        try
        {
            ripper.Dispose();
        }
        catch (Exception e)
        {
            Logger.Warning(e, "Failed to dispose of a ripper");
        }
    }

    /// <summary>Disposes every ripper and the driver pool.</summary>
    private void DisposeRippers()
    {
        List<IUrlRipper> rippers;
        WebDriverPool? pool;
        lock (_ripsLock)
        {
            rippers = _activeRips.Select(r => r.Ripper).Concat(_idleRippers).ToList();
            if (_stoppedRipper is not null && !rippers.Contains(_stoppedRipper))
            {
                rippers.Add(_stoppedRipper);
            }

            _idleRippers.Clear();
            pool = _webDriverPool;
            _webDriverPool = null;
        }

        foreach (var ripper in rippers)
        {
            DisposeRipper(ripper);
        }

        pool?.Dispose();
    }
}
