using System.Collections.Concurrent;
using NicheImageRipper.Core.DataStructures;
using NicheImageRipper.Core.Enums;
using NicheImageRipper.Core.FileDownloading;
using NicheImageRipper.Core.Logging;
using NicheImageRipper.Sdk.Configuration;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.FileDownloading;
using Ripper = NicheImageRipper.Core.NicheImageRipper;

namespace NicheImageRipper.Core.Tests;

/// <summary>
///     The rip loop with fake rippers whose rips finish when the test says. A URL's site is its host. Runs in the
///     data folder collection, since it changes the process-wide config.
/// </summary>
[Collection(DataFolderCollection.Name)]
public sealed class RipSchedulerTest : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    // Long enough for a rip that shouldn't start to have started if it were going to
    private static readonly TimeSpan SettleTime = TimeSpan.FromMilliseconds(200);

    private readonly GeneralConfig _config = Config.Instance;
    private readonly int _originalMaxConcurrentRips;
    private readonly int _originalMaxRetries;
    private readonly int _originalRetryDelay;
    private readonly bool _originalSaveUnfinishedUrls;

    private readonly RipHarness _harness = new();
    private readonly Ripper _ripper;

    public RipSchedulerTest()
    {
        _originalMaxConcurrentRips = _config.MaxConcurrentRips;
        _originalMaxRetries = _config.MaxRetries;
        _originalRetryDelay = _config.RetryDelay;
        _originalSaveUnfinishedUrls = _config.SaveUnfinishedUrls;
        _config.MaxRetries = 1;
        _config.RetryDelay = 0;
        _config.SaveUnfinishedUrls = false;

        _ripper = new Ripper
        {
            RipperFactory = () => new FakeRipper(_harness),
            SiteKeyResolver = url => new Uri(url).Host,
        };
    }

    public void Dispose()
    {
        _ripper.Dispose();
        _config.MaxConcurrentRips = _originalMaxConcurrentRips;
        _config.MaxRetries = _originalMaxRetries;
        _config.RetryDelay = _originalRetryDelay;
        _config.SaveUnfinishedUrls = _originalSaveUnfinishedUrls;
    }

    private void Queue(params string[] urls)
    {
        foreach (var url in urls)
        {
            _ripper.ForceQueueUrls(url);
        }
    }

    [Fact]
    public async Task EmptyQueueHasNothingToRip()
    {
        // Front ends only carry out the queue completion action (e.g. shutting down) when something was ripped
        Assert.Equal(RipStopReason.NothingToRip, await _ripper.Rip().WaitAsync(Timeout));
    }

    [Fact]
    public async Task OneAtATimeByDefault()
    {
        _config.MaxConcurrentRips = 1;
        Queue("https://a.test/1", "https://b.test/1");

        var rip = _ripper.Rip();
        await _harness.Started("https://a.test/1");
        await Task.Delay(SettleTime);
        Assert.False(_harness.HasStarted("https://b.test/1"));
        Assert.Equal(["https://a.test/1"], _ripper.ActiveUrls);

        _harness.Finish("https://a.test/1");
        await _harness.Started("https://b.test/1");
        _harness.Finish("https://b.test/1");

        Assert.Equal(RipStopReason.QueueFinished, await rip.WaitAsync(Timeout));
        Assert.Equal(["https://a.test/1", "https://b.test/1"], _harness.StartOrder);
        Assert.Empty(_ripper.GetUrlQueueSnapshot());
    }

    [Fact]
    public async Task DifferentSitesRipTogetherWhileSameSiteWaits()
    {
        _config.MaxConcurrentRips = 2;
        Queue("https://a.test/1", "https://a.test/2", "https://b.test/1");

        var rip = _ripper.Rip();
        await _harness.Started("https://a.test/1");
        await _harness.Started("https://b.test/1");
        await Task.Delay(SettleTime);
        Assert.False(_harness.HasStarted("https://a.test/2"));
        Assert.Equal(["https://a.test/1", "https://b.test/1"], _ripper.ActiveUrls);

        _harness.Finish("https://a.test/1");
        await _harness.Started("https://a.test/2");
        _harness.Finish("https://a.test/2");
        _harness.Finish("https://b.test/1");

        Assert.Equal(RipStopReason.QueueFinished, await rip.WaitAsync(Timeout));
        Assert.Empty(_ripper.GetUrlQueueSnapshot());
        Assert.Null(_ripper.CurrentUrl);
    }

    [Fact]
    public async Task NoMoreThanMaxConcurrentRips()
    {
        _config.MaxConcurrentRips = 2;
        Queue("https://a.test/1", "https://b.test/1", "https://c.test/1");

        var rip = _ripper.Rip();
        await _harness.Started("https://a.test/1");
        await _harness.Started("https://b.test/1");
        await Task.Delay(SettleTime);
        Assert.False(_harness.HasStarted("https://c.test/1"));

        _harness.Finish("https://b.test/1");
        await _harness.Started("https://c.test/1");
        _harness.Finish("https://a.test/1");
        _harness.Finish("https://c.test/1");

        Assert.Equal(RipStopReason.QueueFinished, await rip.WaitAsync(Timeout));
        Assert.True(_harness.RippersCreated <= 2, $"{_harness.RippersCreated} rippers were created");
    }

    [Fact]
    public async Task UrlOfAnotherSiteQueuedMidRipStartsStraightAway()
    {
        _config.MaxConcurrentRips = 2;
        Queue("https://a.test/1");

        var rip = _ripper.Rip();
        await _harness.Started("https://a.test/1");
        Queue("https://b.test/1");
        await _harness.Started("https://b.test/1");
        Assert.False(rip.IsCompleted);

        _harness.Finish("https://a.test/1");
        _harness.Finish("https://b.test/1");
        Assert.Equal(RipStopReason.QueueFinished, await rip.WaitAsync(Timeout));
    }

    [Fact]
    public async Task FailedRipKeepsItsWorkerWhileTheOthersCarryOn()
    {
        _config.MaxConcurrentRips = 2;
        Queue("https://a.test/1", "https://a.test/2", "https://b.test/1", "https://c.test/1");

        var rip = _ripper.Rip();
        await _harness.Started("https://a.test/1");
        await _harness.Started("https://b.test/1");

        _harness.Fail("https://a.test/1", new InvalidOperationException("a failed"));
        await WaitUntil(() => _ripper.GetActiveRips().Any(r => r.Failed));
        var failed = Assert.Single(_ripper.GetActiveRips(), r => r.Url == "https://a.test/1");
        Assert.True(failed.Failed);
        Assert.Equal("a failed", failed.Error);
        Assert.True(_ripper.GetCurrentRipFiles("https://a.test/1").Stopped);

        // The failed worker keeps its slot, so with both slots taken nothing new starts yet
        await Task.Delay(SettleTime);
        Assert.False(_harness.HasStarted("https://c.test/1"));

        // The other worker goes on to the next URL, but not to one of the failed rip's site
        _harness.Finish("https://b.test/1");
        await _harness.Started("https://c.test/1");
        await Task.Delay(SettleTime);
        Assert.False(_harness.HasStarted("https://a.test/2"));
        Assert.False(rip.IsCompleted);

        // Once nothing else is ripping, ripping stops and the failure is rethrown
        _harness.Finish("https://c.test/1");
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => rip.WaitAsync(Timeout));
        Assert.Equal("a failed", error.Message);
        Assert.Empty(_ripper.GetActiveRips());
        Assert.False(_ripper.RestartRip("https://a.test/1"));
        Assert.Equal(["https://a.test/1", "https://a.test/2"], _ripper.GetUrlQueueSnapshot());
        Assert.False(_ripper.IsRipping);
    }

    [Fact]
    public async Task RestartedRipResumesOnTheSameWorkerAndRipper()
    {
        _config.MaxConcurrentRips = 2;
        Queue("https://a.test/1", "https://b.test/1");

        var rip = _ripper.Rip();
        await _harness.Started("https://a.test/1");
        await _harness.Started("https://b.test/1");
        var worker = _ripper.GetActiveRips().Single(r => r.Url == "https://a.test/1").Worker;
        var ripper = _harness.RipperOf("https://a.test/1");

        _harness.Fail("https://a.test/1", new InvalidOperationException("a failed"));
        await WaitUntil(() => _ripper.GetActiveRips().Any(r => r.Failed));
        Assert.False(_ripper.RestartRip("https://b.test/1")); // Hasn't failed
        Assert.True(_ripper.RestartRip("https://a.test/1"));

        await _harness.Started("https://a.test/1", times: 2);
        Assert.Same(ripper, _harness.RipperOf("https://a.test/1"));
        var restarted = _ripper.GetActiveRips().Single(r => r.Url == "https://a.test/1");
        Assert.Equal(worker, restarted.Worker);
        Assert.False(restarted.Failed);
        Assert.Null(restarted.Error);

        _harness.Finish("https://a.test/1");
        _harness.Finish("https://b.test/1");
        Assert.Equal(RipStopReason.QueueFinished, await rip.WaitAsync(Timeout));
        Assert.Empty(_ripper.GetUrlQueueSnapshot());
    }

    [Fact]
    public async Task CleanStartedRipStartsFromScratchOnTheSameWorker()
    {
        _config.MaxConcurrentRips = 2;
        Queue("https://a.test/1", "https://b.test/1");

        var rip = _ripper.Rip();
        await _harness.Started("https://a.test/1");
        await _harness.Started("https://b.test/1");
        var worker = _ripper.GetActiveRips().Single(r => r.Url == "https://a.test/1").Worker;
        var ripper = (FakeRipper)_harness.RipperOf("https://a.test/1");
        Assert.Equal([null], ripper.CleanStartUrlsAtRip);

        _harness.Fail("https://a.test/1", new InvalidOperationException("a failed"));
        await WaitUntil(() => _ripper.GetActiveRips().Any(r => r.Failed));
        Assert.False(_ripper.RestartRip("https://b.test/1", cleanStart: true)); // Hasn't failed
        Assert.True(_ripper.RestartRip("https://a.test/1", cleanStart: true));

        await _harness.Started("https://a.test/1", times: 2);
        Assert.Same(ripper, _harness.RipperOf("https://a.test/1"));
        Assert.Equal(worker, _ripper.GetActiveRips().Single(r => r.Url == "https://a.test/1").Worker);
        Assert.Equal([null, "https://a.test/1"], ripper.CleanStartUrlsAtRip);

        // Only that restart starts from scratch; a plain restart after it resumes again
        _harness.Fail("https://a.test/1", new InvalidOperationException("a failed again"));
        await WaitUntil(() => _ripper.GetActiveRips().Any(r => r.Failed));
        Assert.True(_ripper.RestartRip("https://a.test/1"));
        await WaitUntil(() => ripper.CleanStartUrlsAtRip.Count == 3);
        Assert.Equal([null, "https://a.test/1", null], ripper.CleanStartUrlsAtRip);

        _harness.Finish("https://a.test/1");
        _harness.Finish("https://b.test/1");
        Assert.Equal(RipStopReason.QueueFinished, await rip.WaitAsync(Timeout));
    }

    [Fact]
    public async Task RestartFailedRipsRestartsEveryOne()
    {
        _config.MaxConcurrentRips = 3;
        Queue("https://a.test/1", "https://b.test/1", "https://c.test/1");

        var rip = _ripper.Rip();
        await _harness.Started("https://a.test/1");
        await _harness.Started("https://b.test/1");
        await _harness.Started("https://c.test/1");

        _harness.Fail("https://a.test/1", new InvalidOperationException("a failed"));
        _harness.Fail("https://b.test/1", new InvalidOperationException("b failed"));
        await WaitUntil(() => _ripper.GetActiveRips().Count(r => r.Failed) == 2);
        Assert.Equal(2, _ripper.RestartFailedRips());
        Assert.Equal(0, _ripper.RestartFailedRips());

        await _harness.Started("https://a.test/1", times: 2);
        await _harness.Started("https://b.test/1", times: 2);
        _harness.Finish("https://a.test/1");
        _harness.Finish("https://b.test/1");
        _harness.Finish("https://c.test/1");
        Assert.Equal(RipStopReason.QueueFinished, await rip.WaitAsync(Timeout));
    }

    [Fact]
    public async Task DequeuingAFailedUrlFreesItsWorker()
    {
        _config.MaxConcurrentRips = 2;
        Queue("https://a.test/1", "https://a.test/2", "https://b.test/1");

        var rip = _ripper.Rip();
        await _harness.Started("https://a.test/1");
        await _harness.Started("https://b.test/1");

        _harness.Fail("https://a.test/1", new InvalidOperationException("a failed"));
        await WaitUntil(() => _ripper.GetActiveRips().Any(r => r.Failed));
        _ripper.DequeueUrls(["https://a.test/1"]);

        // Its site is free again
        await _harness.Started("https://a.test/2");
        Assert.DoesNotContain("https://a.test/1", _ripper.ActiveUrls);

        _harness.Finish("https://a.test/2");
        _harness.Finish("https://b.test/1");
        Assert.Equal(RipStopReason.QueueFinished, await rip.WaitAsync(Timeout));
    }

    [Fact]
    public async Task FullDiskCancelsTheOtherRips()
    {
        _config.MaxConcurrentRips = 2;
        Queue("https://a.test/1", "https://b.test/1", "https://c.test/1");

        var rip = _ripper.Rip();
        await _harness.Started("https://a.test/1");
        await _harness.Started("https://b.test/1");

        _harness.Fail("https://a.test/1", DiskFull());

        Assert.Equal(RipStopReason.OutOfDiskSpace, await rip.WaitAsync(Timeout));
        Assert.True(_harness.WasCancelled("https://b.test/1"));
        Assert.False(_harness.HasStarted("https://c.test/1"));
        Assert.Equal(["https://a.test/1", "https://b.test/1", "https://c.test/1"], _ripper.GetUrlQueueSnapshot());
    }

    [Fact]
    public async Task OverallProgressAddsUpEveryRip()
    {
        _config.MaxConcurrentRips = 2;
        var overall = new ConcurrentQueue<(int Current, int Total)>();
        _ripper.OnProgressChanged += (current, total) => overall.Enqueue((current, total));
        Queue("https://a.test/1", "https://b.test/1");

        var rip = _ripper.Rip();
        await _harness.Started("https://a.test/1");
        await _harness.Started("https://b.test/1");
        _harness.Progress("https://a.test/1", 2, 10);
        _harness.Progress("https://b.test/1", 3, 5);

        Assert.Equal((5, 15), overall.Last());
        Assert.Equal([new ActiveRipInfo("https://a.test/1", 2, 10, 1), new ActiveRipInfo("https://b.test/1", 3, 5, 2)],
            _ripper.GetActiveRips());

        _harness.Finish("https://a.test/1");
        _harness.Finish("https://b.test/1");
        await rip.WaitAsync(Timeout);
    }

    [Fact]
    public async Task PausingReachesEveryRipAndOnesStartedLater()
    {
        _config.MaxConcurrentRips = 2;
        Queue("https://a.test/1");

        var rip = _ripper.Rip();
        await _harness.Started("https://a.test/1");
        Assert.True(_ripper.Pause());
        Queue("https://b.test/1");
        await _harness.Started("https://b.test/1");

        Assert.True(_harness.RipperOf("https://a.test/1").Paused);
        Assert.True(_harness.RipperOf("https://b.test/1").Paused);

        _ripper.Resume();
        Assert.False(_harness.RipperOf("https://a.test/1").Paused);
        _harness.Finish("https://a.test/1");
        _harness.Finish("https://b.test/1");
        await rip.WaitAsync(Timeout);
    }

    [Fact]
    public async Task EachRipsLogsAreTaggedWithItsWorker()
    {
        _config.MaxConcurrentRips = 2;
        Queue("https://a.test/1", "https://b.test/1");

        var rip = _ripper.Rip();
        await _harness.Started("https://a.test/1");
        await _harness.Started("https://b.test/1");
        _harness.Finish("https://a.test/1");
        // A's worker is free again, so the next URL takes it
        Queue("https://c.test/1");
        await _harness.Started("https://c.test/1");
        _harness.Finish("https://b.test/1");
        _harness.Finish("https://c.test/1");
        await rip.WaitAsync(Timeout);

        Assert.Equal(1, _harness.LoggedWorker("https://a.test/1"));
        Assert.Equal(2, _harness.LoggedWorker("https://b.test/1"));
        Assert.Equal(1, _harness.LoggedWorker("https://c.test/1"));
    }

    [Fact]
    public async Task SecondRipWhileRippingIsRejected()
    {
        Queue("https://a.test/1");
        var rip = _ripper.Rip();
        await _harness.Started("https://a.test/1");

        await Assert.ThrowsAsync<InvalidOperationException>(() => _ripper.Rip());

        _harness.Finish("https://a.test/1");
        await rip.WaitAsync(Timeout);
    }

    [Fact]
    public async Task EveryWorkersFinishedRipIsAddedToHistory()
    {
        _config.MaxConcurrentRips = 2;
        using var ripper = NewHistoryRipper();
        var updates = 0;
        ripper.OnHistoryUpdated += () => Interlocked.Increment(ref updates);
        _harness.WithNewItems("https://a.test/1", "https://b.test/1");
        ripper.ForceQueueUrls("https://a.test/1");
        ripper.ForceQueueUrls("https://b.test/1");
        ripper.ForceQueueUrls("https://c.test/1");

        var rip = ripper.Rip();
        await _harness.Started("https://a.test/1");
        await _harness.Started("https://b.test/1");
        // Finished out of start order, so the second worker's rip is recorded first
        _harness.Finish("https://b.test/1");
        await _harness.Started("https://c.test/1");
        _harness.Finish("https://a.test/1");
        _harness.Finish("https://c.test/1");

        Assert.Equal(RipStopReason.QueueFinished, await rip.WaitAsync(Timeout));
        // c.test had no new items (a gallery update with nothing to download), so it isn't recorded
        Assert.Equal(["https://b.test/1", "https://a.test/1"], ripper.Recorded);
        Assert.Equal(2, Volatile.Read(ref updates));
    }

    [Fact]
    public async Task HistoryWriteFailureDoesNotFailTheFinishedRip()
    {
        _config.MaxConcurrentRips = 2;
        using var ripper = NewHistoryRipper();
        ripper.FailWrites = true;
        var updates = 0;
        ripper.OnHistoryUpdated += () => Interlocked.Increment(ref updates);
        _harness.WithNewItems("https://a.test/1");
        ripper.ForceQueueUrls("https://a.test/1");

        var rip = ripper.Rip();
        await _harness.Started("https://a.test/1");
        _harness.Finish("https://a.test/1");

        // The rip finished, so its worker is let go rather than left waiting for a restart
        Assert.Equal(RipStopReason.QueueFinished, await rip.WaitAsync(Timeout));
        Assert.Empty(ripper.GetActiveRips());
        Assert.Empty(ripper.GetUrlQueueSnapshot());
        Assert.Equal(0, Volatile.Read(ref updates));
    }

    private HistoryRipper NewHistoryRipper() => new()
    {
        RipperFactory = () => new FakeRipper(_harness),
        SiteKeyResolver = url => new Uri(url).Host,
    };

    /// <summary>Records history writes instead of touching the database, or fails them.</summary>
    private sealed class HistoryRipper : Ripper
    {
        private readonly ConcurrentQueue<string> _recorded = new();

        public bool FailWrites { get; set; }

        public List<string> Recorded => [.._recorded];

        public override void UpdateHistory(RipInfo ripInfo, string url)
        {
            if (FailWrites)
            {
                throw new InvalidOperationException("database is locked");
            }

            _recorded.Enqueue(url);
        }
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(Timeout);
        while (!condition())
        {
            await Task.Delay(10, timeout.Token);
        }
    }

    private static IOException DiskFull() =>
        new("There is not enough space on the disk.",
            OperatingSystem.IsWindows() ? unchecked((int)0x80070070) : 28);

    /// <summary>Tracks the fake rips: which started, and lets the test finish, fail or report progress for each.</summary>
    private sealed class RipHarness
    {
        private readonly ConcurrentDictionary<string, TaskCompletionSource> _started = new();
        private readonly ConcurrentDictionary<string, TaskCompletionSource> _restarted = new();
        private readonly ConcurrentDictionary<string, TaskCompletionSource> _gates = new();
        private readonly ConcurrentDictionary<string, FakeRipper> _rippers = new();
        private readonly ConcurrentQueue<string> _startOrder = new();
        private readonly ConcurrentDictionary<string, bool> _cancelled = new();
        private readonly ConcurrentDictionary<string, bool> _newItems = new();
        private int _rippersCreated;

        public List<string> StartOrder => [.._startOrder];
        public int RippersCreated => Volatile.Read(ref _rippersCreated);

        public void Created() => Interlocked.Increment(ref _rippersCreated);

        /// <summary>Waits for the rip of <paramref name="url"/> to start, or with 2 <paramref name="times"/> to restart.</summary>
        public Task Started(string url, int times = 1) =>
            Signal(times == 1 ? _started : _restarted, url).Task.WaitAsync(Timeout);
        public bool HasStarted(string url) => Signal(_started, url).Task.IsCompleted;
        public bool WasCancelled(string url) => _cancelled.ContainsKey(url);

        /// <summary>Makes the rips of <paramref name="urls"/> download something, so they're added to the history.</summary>
        public void WithNewItems(params string[] urls)
        {
            foreach (var url in urls)
            {
                _newItems[url] = true;
            }
        }

        public bool HasNewItems(string? url) => url is not null && _newItems.ContainsKey(url);
        public FakeRipper RipperOf(string url) => _rippers[url];

        public void Finish(string url) => Signal(_gates, url).TrySetResult();
        public void Fail(string url, Exception exception) => Signal(_gates, url).TrySetException(exception);
        public void Progress(string url, int current, int total) => _rippers[url].ReportProgress(current, total);

        private readonly RipLogContextTest.CapturingLogger _log = new();

        /// <summary>The worker tag on what the rip of <paramref name="url"/> logged.</summary>
        public int? LoggedWorker(string url) =>
            RipLogContext.WorkerOf(_log.Events.Single(e => RipLogContext.UrlOf(e) == url));

        public async Task Rip(FakeRipper ripper, string url, CancellationToken cancellationToken)
        {
            // Logged the way parsers and downloads log, so it's tagged only if the rip's log context reaches them
            _log.Logger.Information("Ripping {Url}", url);
            _rippers[url] = ripper;
            _startOrder.Enqueue(url);
            // A restart waits on a new gate, since the old one already failed
            var gate = _gates.AddOrUpdate(url, _ => NewSignal(), (_, old) => old.Task.IsCompleted ? NewSignal() : old);
            if (!Signal(_started, url).TrySetResult())
            {
                Signal(_restarted, url).TrySetResult();
            }

            try
            {
                await gate.Task.WaitAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                _cancelled[url] = true;
                throw;
            }
        }

        private static TaskCompletionSource Signal(ConcurrentDictionary<string, TaskCompletionSource> signals,
                                                   string url) =>
            signals.GetOrAdd(url, _ => NewSignal());

        private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private sealed class FakeRipper : IUrlRipper
    {
        private readonly RipHarness _harness;
        private string? _url;

        public FakeRipper(RipHarness harness)
        {
            _harness = harness;
            harness.Created();
        }

        public RipInfo FolderInfo { get; } = new() { Urls = [] };
        // Only rips a test gives new items reach the history, and those tests keep it off the database
        public bool NoNewItems => !_harness.HasNewItems(_url);
        public IReadOnlyCollection<FailedUrlEntry> Failures => [];
        public int CurrentIndex => 0;
        public bool Paused { get; set; }
        public bool LastRipFinished { get; private set; } = true;
        public string? CleanStartUrl { get; set; }

        /// <summary>What <see cref="CleanStartUrl"/> was as each rip started.</summary>
        public ConcurrentQueue<string?> CleanStartUrlsAtRip { get; } = new();

        public event FileRipper.ProgressChangedHandler? OnProgressChanged;

        public async Task Rip(string url, CancellationToken cancellationToken = default)
        {
            _url = url;
            CleanStartUrlsAtRip.Enqueue(CleanStartUrl);
            LastRipFinished = false;
            OnProgressChanged?.Invoke(0, 0);
            await _harness.Rip(this, url, cancellationToken);
            LastRipFinished = true;
        }

        public void ReportProgress(int current, int total) => OnProgressChanged?.Invoke(current, total);

        public CurrentRipFiles GetCurrentRipFiles() => new(_url, null, !LastRipFinished, []);

        public Task<bool> SkipCurrentFile(CancellationToken cancellationToken = default) => Task.FromResult(false);

        public Task SaveCurrentRipPosition(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public void Dispose()
        {
        }
    }
}
