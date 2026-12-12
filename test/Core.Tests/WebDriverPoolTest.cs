using NicheImageRipper.Core.Driver;
using NicheImageRipper.Sdk.Driver;

namespace NicheImageRipper.Core.Tests;

/// <summary>The pool with drivers that run no browser.</summary>
public sealed class WebDriverPoolTest
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    // Long enough for an acquire that should be waiting to have finished if it weren't
    private static readonly TimeSpan SettleTime = TimeSpan.FromMilliseconds(200);

    private int _created;

    /// <param name="failNonHeadless">Whether starting a non-headless driver throws.</param>
    private WebDriverPool Pool(int capacity, bool failNonHeadless = false) =>
        new(capacity, headless =>
        {
            if (!headless && failNonHeadless)
            {
                throw new InvalidOperationException("no display");
            }

            Interlocked.Increment(ref _created);
            return new FakeDriver(headless);
        }, driver => driver);

    [Fact]
    public async Task CapHoldsAcrossBothKindsUnderContention()
    {
        const int capacity = 2;
        using var pool = Pool(capacity);
        var leased = 0;
        var maxLeased = 0;
        var maxExisting = 0;

        var workers = Enumerable.Range(0, 24).Select(i => Task.Run(async () =>
        {
            var driver = await pool.AcquireDriverAsync(headless: i % 3 != 0);
            var nowLeased = Interlocked.Increment(ref leased);
            InterlockedMax(ref maxLeased, nowLeased);
            InterlockedMax(ref maxExisting, pool.CurrentCount);
            await Task.Delay(5);
            Interlocked.Decrement(ref leased);
            pool.ReleaseDriver(driver);
        }));
        await Task.WhenAll(workers).WaitAsync(Timeout);

        Assert.True(maxLeased <= capacity, $"{maxLeased} drivers were leased at once");
        Assert.True(maxExisting <= capacity, $"{maxExisting} drivers existed at once");
        Assert.True(pool.CurrentCount <= capacity);
    }

    [Fact]
    public async Task IdleDriverOfTheOtherKindMakesRoom()
    {
        using var pool = Pool(1);
        pool.ReleaseDriver(await pool.AcquireDriverAsync(headless: true));

        var driver = await pool.AcquireDriverAsync(headless: false).WaitAsync(Timeout);

        Assert.False(driver.IsHeadless);
        Assert.Equal(1, pool.CurrentCount);
        Assert.Equal(2, _created);
    }

    [Fact]
    public async Task IdleDriverOfTheSameKindIsReused()
    {
        using var pool = Pool(1);
        var first = await pool.AcquireDriverAsync(headless: true);
        pool.ReleaseDriver(first);

        Assert.Same(first, await pool.AcquireDriverAsync(headless: true));
        Assert.Equal(1, _created);
    }

    [Fact]
    public async Task AcquireWaitsWhileFullAndCanBeCancelled()
    {
        using var pool = Pool(1);
        var held = await pool.AcquireDriverAsync(headless: true);

        using var cancellation = new CancellationTokenSource();
        var waiting = pool.AcquireDriverAsync(headless: true, cancellation.Token);
        await Task.Delay(SettleTime);
        Assert.False(waiting.IsCompleted);

        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting.WaitAsync(Timeout));

        // The cancelled wait didn't take the slot
        pool.ReleaseDriver(held);
        Assert.Same(held, await pool.AcquireDriverAsync(headless: true).WaitAsync(Timeout));
    }

    [Fact]
    public async Task SwapKeepsTheLeaseWhileOthersWait()
    {
        using var pool = Pool(1);
        var held = await pool.AcquireDriverAsync(headless: true);
        var waiting = pool.AcquireDriverAsync(headless: true);

        var swapped = pool.SwapDriver(held, headless: false);

        Assert.False(swapped.IsHeadless);
        await Task.Delay(SettleTime);
        Assert.False(waiting.IsCompleted);
        Assert.Equal(1, pool.CurrentCount);

        pool.ReleaseDriver(swapped);
        await waiting.WaitAsync(Timeout);
    }

    [Fact]
    public async Task FailedSwapGivesTheLeaseUp()
    {
        using var pool = Pool(1, failNonHeadless: true);
        var held = await pool.AcquireDriverAsync(headless: true);

        Assert.Throws<InvalidOperationException>(() => pool.SwapDriver(held, headless: false));

        // The slot is free again, so the next caller gets a driver without waiting. A pool of one had to destroy the
        // previous driver to make room, so it's a new one
        var next = await pool.AcquireDriverAsync(headless: true).WaitAsync(Timeout);
        Assert.NotSame(held, next);
        Assert.Equal(1, pool.CurrentCount);
    }

    [Fact]
    public async Task FailedSwapWithRoomToSpareKeepsThePreviousDriver()
    {
        using var pool = Pool(2, failNonHeadless: true);
        var held = await pool.AcquireDriverAsync(headless: true);

        Assert.Throws<InvalidOperationException>(() => pool.SwapDriver(held, headless: false));

        Assert.Same(held, await pool.AcquireDriverAsync(headless: true).WaitAsync(Timeout));
    }

    [Fact]
    public async Task SecondReleaseIsIgnored()
    {
        using var pool = Pool(1);
        var driver = await pool.AcquireDriverAsync(headless: true);
        pool.ReleaseDriver(driver);
        pool.ReleaseDriver(driver);

        // Had the second release counted, two callers could lease from a pool of one
        var first = await pool.AcquireDriverAsync(headless: true);
        var second = pool.AcquireDriverAsync(headless: true);
        await Task.Delay(SettleTime);
        Assert.False(second.IsCompleted);

        pool.ReleaseDriver(first);
        await second.WaitAsync(Timeout);
    }

    private static void InterlockedMax(ref int target, int value)
    {
        var current = Volatile.Read(ref target);
        while (value > current)
        {
            var previous = Interlocked.CompareExchange(ref target, value, current);
            if (previous == current)
            {
                return;
            }

            current = previous;
        }
    }

    private sealed class FakeDriver(bool headless) : WebDriver(headless, null);
}
