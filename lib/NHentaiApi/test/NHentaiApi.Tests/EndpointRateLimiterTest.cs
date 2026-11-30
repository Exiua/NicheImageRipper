using System.Diagnostics;
using NHentaiApi.RateLimiting;

namespace NHentaiApi.Tests;

public class EndpointRateLimiterTest
{
    private static readonly TimeSpan Tolerance = TimeSpan.FromMilliseconds(30);

    [Fact]
    public async Task RequestsBeyondTheBudgetWaitForTheWindow()
    {
        var window = TimeSpan.FromMilliseconds(300);
        var limiter = new EndpointRateLimiter([new RateLimit(2, window)]);
        var stopwatch = Stopwatch.StartNew();
        // 2 per window: starts at ~0, 0, 1w, 1w, 2w
        for (var i = 0; i < 5; i++)
        {
            await limiter.WaitAsync(TestContext.Current.CancellationToken);
        }

        Assert.True(stopwatch.Elapsed >= window * 2 - Tolerance, $"Elapsed {stopwatch.Elapsed}");
    }

    [Fact]
    public async Task RequestsWithinTheBudgetDoNotWait()
    {
        var limiter = new EndpointRateLimiter([new RateLimit(3, TimeSpan.FromSeconds(10))]);
        var stopwatch = Stopwatch.StartNew();
        for (var i = 0; i < 3; i++)
        {
            await limiter.WaitAsync(TestContext.Current.CancellationToken);
        }

        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(1), $"Elapsed {stopwatch.Elapsed}");
    }

    [Fact]
    public async Task EveryLimitIsEnforced()
    {
        // The short limit allows the third start at 200ms, but the long one holds it to 1s
        var limiter = new EndpointRateLimiter([
            new RateLimit(2, TimeSpan.FromMilliseconds(200)),
            new RateLimit(2, TimeSpan.FromSeconds(1))
        ]);
        var stopwatch = Stopwatch.StartNew();
        for (var i = 0; i < 3; i++)
        {
            await limiter.WaitAsync(TestContext.Current.CancellationToken);
        }

        Assert.True(stopwatch.Elapsed >= TimeSpan.FromSeconds(1) - Tolerance, $"Elapsed {stopwatch.Elapsed}");
    }

    [Fact]
    public async Task PauseHoldsRequestsBack()
    {
        var limiter = new EndpointRateLimiter([new RateLimit(100, TimeSpan.FromSeconds(1))]);
        var pause = TimeSpan.FromMilliseconds(400);
        limiter.Pause(pause);
        // A shorter pause can't cut the longer one short
        limiter.Pause(TimeSpan.FromMilliseconds(50));
        var stopwatch = Stopwatch.StartNew();
        await limiter.WaitAsync(TestContext.Current.CancellationToken);

        Assert.True(stopwatch.Elapsed >= pause - Tolerance, $"Elapsed {stopwatch.Elapsed}");
    }

    [Fact]
    public async Task WaitingCanBeCancelled()
    {
        var limiter = new EndpointRateLimiter([new RateLimit(1, TimeSpan.FromMinutes(1))]);
        await limiter.WaitAsync(TestContext.Current.CancellationToken);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => limiter.WaitAsync(cts.Token));
    }

    [Fact]
    public void RejectsInvalidLimits()
    {
        Assert.Throws<ArgumentException>(() => new EndpointRateLimiter([]));
        Assert.Throws<ArgumentException>(() => new EndpointRateLimiter([new RateLimit(0, TimeSpan.FromMinutes(1))]));
    }
}
