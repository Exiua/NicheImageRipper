using NicheImageRipper.Sdk.Driver;
using Serilog;

namespace NicheImageRipper.Core.Driver;

/// <summary>
///     A capped pool of WebDrivers, headless and not. At most <c>maxCapacity</c> drivers are leased at once, and at
///     most that many exist at all: when a driver of one kind is needed and the pool is full, an idle driver of the
///     other kind is destroyed to make room.
/// </summary>
/// <remarks>
///     The semaphore counts free leases. Everything else (the idle lists, the leased set and drivers still being
///     created) is guarded by one lock, so checking for room and claiming it happen together.
/// </remarks>
public class WebDriverPool : IDisposable
{
    private readonly List<WebDriver> _idleHeadless = [];
    private readonly List<WebDriver> _idleNonHeadless = [];
    private readonly HashSet<WebDriver> _leased = new(ReferenceEqualityComparer.Instance);
    private readonly Lock _lock = new();
    private readonly SemaphoreSlim _leases;
    private readonly int _maxCapacity;
    private readonly ILogger _logger = Log.ForContext<WebDriverPool>();

    // Drivers being created outside the lock, counted so the cap holds while they start
    private int _creating;
    private bool _disposed;

    // Seams for tests, which hand out drivers that run no browser
    private readonly Func<bool, WebDriver> _createDriver;
    private readonly Func<WebDriver, WebDriver> _checkHealth;

    public WebDriverPool(int maxCapacity) : this(maxCapacity, headless => new WebDriver(headless), null)
    {
    }

    /// <param name="maxCapacity">Most drivers that can exist at once.</param>
    /// <param name="createDriver">Starts a driver, headless or not.</param>
    /// <param name="checkHealth">Readies an idle driver for reuse; defaults to loading a page and regenerating it on failure.</param>
    internal WebDriverPool(int maxCapacity, Func<bool, WebDriver> createDriver,
                           Func<WebDriver, WebDriver>? checkHealth)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxCapacity, 1);
        _maxCapacity = maxCapacity;
        _leases = new SemaphoreSlim(maxCapacity, maxCapacity);
        _createDriver = createDriver;
        _checkHealth = checkHealth ?? CheckWebDriverHealth;
    }

    /// <summary>Drivers that currently exist (idle, leased or being created).</summary>
    public int CurrentCount
    {
        get
        {
            lock (_lock)
            {
                return ExistingCount;
            }
        }
    }

    private int ExistingCount => _idleHeadless.Count + _idleNonHeadless.Count + _leased.Count + _creating;

    /// <summary>Leases an idle driver (health-checked first) or creates one, blocking while the pool is full.</summary>
    public WebDriver AcquireDriver(bool headless)
    {
        _logger.Debug("Waiting for an available WebDriver {{ headless = {Headless} }}", headless);
        _leases.Wait();
        return LeaseWithinSlot(headless);
    }

    /// <summary>Leases an idle driver (health-checked first) or creates one, waiting while the pool is full.</summary>
    public async Task<WebDriver> AcquireDriverAsync(bool headless, CancellationToken cancellationToken = default)
    {
        _logger.Debug("Waiting for an available WebDriver {{ headless = {Headless} }}", headless);
        await _leases.WaitAsync(cancellationToken);
        return LeaseWithinSlot(headless);
    }

    /// <summary>
    ///     Swaps a leased driver for one of the other kind without giving up its lease, so it can't be left waiting
    ///     for a slot other callers took in the meantime. Returns <paramref name="current"/> if it's already the kind
    ///     wanted.
    /// </summary>
    /// <remarks>
    ///     If no driver of the wanted kind can be had, the lease is given up before the exception is rethrown, so the
    ///     caller holds nothing. <paramref name="current"/> stays in the pool, unless it was destroyed to make room.
    /// </remarks>
    public WebDriver SwapDriver(WebDriver current, bool headless)
    {
        ArgumentNullException.ThrowIfNull(current);
        if (current.IsHeadless == headless)
        {
            return current;
        }

        lock (_lock)
        {
            if (!_leased.Remove(current))
            {
                throw new InvalidOperationException("The driver to swap isn't leased from this pool");
            }

            IdleList(current.IsHeadless).Add(current);
        }

        // Gives the lease up itself if it fails
        return LeaseWithinSlot(headless);
    }

    /// <summary>
    ///     Returns a leased driver to the idle set. Releasing a driver that isn't currently leased (e.g. a second
    ///     release of the same driver) is logged and ignored, since releasing it again would overflow the semaphore.
    /// </summary>
    public void ReleaseDriver(WebDriver driver)
    {
        ArgumentNullException.ThrowIfNull(driver);

        lock (_lock)
        {
            if (!_leased.Remove(driver))
            {
                _logger.Warning("Ignoring release of a WebDriver that isn't leased (already released?) " +
                                "{{ headless = {Headless} }}", driver.IsHeadless);
                return;
            }

            if (_disposed)
            {
                DisposeDriver(driver);
                return;
            }

            IdleList(driver.IsHeadless).Add(driver);
        }

        _leases.Release();
        _logger.Debug("Released a WebDriver {{ headless = {Headless} }}", driver.IsHeadless);
    }

    /// <summary>Leases a driver for a slot the caller already holds, giving the slot up if no driver can be had.</summary>
    private WebDriver LeaseWithinSlot(bool headless)
    {
        WebDriver? idle;
        WebDriver? toDestroy = null;
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var sameKind = IdleList(headless);
            if (sameKind.Count > 0)
            {
                idle = sameKind[^1];
                sameKind.RemoveAt(sameKind.Count - 1);
                _leased.Add(idle);
            }
            else
            {
                idle = null;
                // The caller holds a slot, so if the pool is full some existing driver is idle, and it's the other kind
                var otherKind = IdleList(!headless);
                if (ExistingCount >= _maxCapacity && otherKind.Count > 0)
                {
                    toDestroy = otherKind[^1];
                    otherKind.RemoveAt(otherKind.Count - 1);
                }

                _creating++;
            }
        }

        if (idle is not null)
        {
            _logger.Debug("Reusing an existing WebDriver {{ headless = {Headless} }}", headless);
            // Outside the lock: the health check loads a page
            return _checkHealth(idle);
        }

        if (toDestroy is not null)
        {
            _logger.Debug("Destroying an idle WebDriver to make room {{ headless = {Headless} }}", toDestroy.IsHeadless);
            DisposeDriver(toDestroy);
        }

        _logger.Debug("Creating a new WebDriver {{ headless = {Headless} }}", headless);
        WebDriver driver;
        try
        {
            driver = _createDriver(headless);
        }
        catch
        {
            lock (_lock)
            {
                _creating--;
            }

            _leases.Release();
            throw;
        }

        lock (_lock)
        {
            _creating--;
            _leased.Add(driver);
        }

        return driver;
    }

    private List<WebDriver> IdleList(bool headless) => headless ? _idleHeadless : _idleNonHeadless;

    private WebDriver CheckWebDriverHealth(WebDriver driver)
    {
        try
        {
            // Any command proves the driver answers; a blank page needs no network, so being offline doesn't
            // look like a dead driver
            driver.Driver.Url = "about:blank";
            return driver;
        }
        catch (Exception e)
        {
            _logger.Error(e, "WebDriver is unreachable. Regenerating the driver.");
            driver.RegenerateDriver();
            return driver;
        }
    }

    private void DisposeDriver(WebDriver driver)
    {
        try
        {
            driver.Dispose();
        }
        catch (Exception e)
        {
            _logger.Error(e, "Failed to dispose of a WebDriver {{ headless = {Headless} }}", driver.IsHeadless);
        }
    }

    /// <summary>Disposes the idle drivers. Leased ones are disposed as they're released.</summary>
    public void Dispose()
    {
        List<WebDriver> idle;
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            idle = [.._idleHeadless, .._idleNonHeadless];
            _idleHeadless.Clear();
            _idleNonHeadless.Clear();
        }

        foreach (var driver in idle)
        {
            DisposeDriver(driver);
        }

        GC.SuppressFinalize(this);
    }

    ~WebDriverPool()
    {
        Dispose();
    }
}
