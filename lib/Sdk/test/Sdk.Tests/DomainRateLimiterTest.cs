using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using NicheImageRipper.Sdk.Configuration;
using NicheImageRipper.Sdk.SiteParsing;

namespace NicheImageRipper.Sdk.Tests;

/// <summary>Discovered by <see cref="DomainRateLimiter.Refresh"/> because this assembly is loaded.</summary>
public sealed class TestRateLimitRule : IRateLimitRule
{
    public const string Domain = "ratelimit.test";
    public static readonly TimeSpan Window = TimeSpan.FromMilliseconds(300);

    public IReadOnlyList<string> Domains => [Domain];
    public int MaxRequests => 2;
    public TimeSpan Interval => Window;
}

/// <summary>A rule whose site turns backoff off through its settings override.</summary>
public sealed class NoBackoffTestRateLimitRule : IRateLimitRule
{
    public const string Domain = "nobackoff.test";
    public const string Site = "nobackoff-test";

    public IReadOnlyList<string> Domains => [Domain];
    public int MaxRequests => 2;
    public TimeSpan Interval => TestRateLimitRule.Window;
    public string SiteName => Site;
}

/// <summary>A rule with a short interval, so Retry-After rather than the stretched interval decides pauses.</summary>
public sealed class EscalationTestRateLimitRule : IRateLimitRule
{
    public const string Domain = "escalate.test";

    public IReadOnlyList<string> Domains => [Domain];
    public int MaxRequests => 100;
    public TimeSpan Interval => TimeSpan.FromMilliseconds(5);
}

public class DomainRateLimiterTest
{
    public DomainRateLimiterTest()
    {
        DomainRateLimiter.Refresh(); // fresh budget per test
    }

    [Fact]
    public async Task RequestsBeyondTheBudgetWaitForTheWindow()
    {
        var stopwatch = Stopwatch.StartNew();
        // 2 per window: starts at ~0, 0, 1w, 1w, 2w
        for (var i = 0; i < 5; i++)
        {
            await DomainRateLimiter.WaitAsync($"https://{TestRateLimitRule.Domain}/{i}",
                TestContext.Current.CancellationToken);
        }

        Assert.True(stopwatch.Elapsed >= TestRateLimitRule.Window * 2 - TimeSpan.FromMilliseconds(20),
            $"Elapsed {stopwatch.Elapsed}");
    }

    [Fact]
    public async Task SubdomainsShareTheRulesBudget()
    {
        await DomainRateLimiter.WaitAsync($"https://{TestRateLimitRule.Domain}/", TestContext.Current.CancellationToken);
        await DomainRateLimiter.WaitAsync($"https://cdn.{TestRateLimitRule.Domain}/", TestContext.Current.CancellationToken);

        var stopwatch = Stopwatch.StartNew();
        await DomainRateLimiter.WaitAsync($"https://api.{TestRateLimitRule.Domain}/", TestContext.Current.CancellationToken);

        Assert.True(stopwatch.Elapsed >= TestRateLimitRule.Window - TimeSpan.FromMilliseconds(20),
            $"Elapsed {stopwatch.Elapsed}");
    }

    [Theory]
    [InlineData("https://unrelated.test/")]
    [InlineData("https://notratelimit.test/")] // suffix match is label-aware
    [InlineData("not a url")]
    public async Task UnmatchedUrlsAreNotThrottled(string url)
    {
        var stopwatch = Stopwatch.StartNew();
        for (var i = 0; i < 10; i++)
        {
            await DomainRateLimiter.WaitAsync(url, TestContext.Current.CancellationToken);
        }

        Assert.True(stopwatch.Elapsed < TestRateLimitRule.Window, $"Elapsed {stopwatch.Elapsed}");
    }

    [Fact]
    public async Task WaitingCanBeCancelled()
    {
        var url = $"https://{TestRateLimitRule.Domain}/";
        await DomainRateLimiter.WaitAsync(url, TestContext.Current.CancellationToken);
        await DomainRateLimiter.WaitAsync(url, TestContext.Current.CancellationToken);

        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => DomainRateLimiter.WaitAsync(url, cts.Token));
    }

    [Fact]
    public async Task ThrottlingPausesTheDomainForRetryAfter()
    {
        var pause = TimeSpan.FromMilliseconds(250);
        DomainRateLimiter.ReportThrottled(new Uri($"https://cdn.{TestRateLimitRule.Domain}/"), pause);

        var stopwatch = Stopwatch.StartNew();
        await DomainRateLimiter.WaitAsync($"https://{TestRateLimitRule.Domain}/", TestContext.Current.CancellationToken);

        Assert.True(stopwatch.Elapsed >= pause - TimeSpan.FromMilliseconds(20), $"Elapsed {stopwatch.Elapsed}");
    }

    [Fact]
    public async Task ThrottlingStretchesTheInterval()
    {
        DomainRateLimiter.ReportThrottled(new Uri($"https://{TestRateLimitRule.Domain}/"), TimeSpan.FromMilliseconds(1));

        var stopwatch = Stopwatch.StartNew();
        // Interval is now 2w: starts at ~0, 0, 2w
        for (var i = 0; i < 3; i++)
        {
            await DomainRateLimiter.WaitAsync($"https://{TestRateLimitRule.Domain}/{i}",
                TestContext.Current.CancellationToken);
        }

        Assert.True(stopwatch.Elapsed >= TestRateLimitRule.Window * 2 - TimeSpan.FromMilliseconds(20),
            $"Elapsed {stopwatch.Elapsed}");
    }

    [Fact]
    public async Task ConsecutiveThrottlesDoubleThePause()
    {
        var retryAfter = TimeSpan.FromMilliseconds(100);
        var url = $"https://{EscalationTestRateLimitRule.Domain}/";
        DomainRateLimiter.ReportThrottled(new Uri(url), retryAfter);
        await DomainRateLimiter.WaitAsync(url, TestContext.Current.CancellationToken);

        // Still 429 after waiting out Retry-After, so the next pause is twice as long
        DomainRateLimiter.ReportThrottled(new Uri(url), retryAfter);
        var stopwatch = Stopwatch.StartNew();
        await DomainRateLimiter.WaitAsync(url, TestContext.Current.CancellationToken);

        Assert.True(stopwatch.Elapsed >= retryAfter * 2 - TimeSpan.FromMilliseconds(20), $"Elapsed {stopwatch.Elapsed}");
    }

    [Fact]
    public async Task ThrottlesDuringAPauseDoNotEscalateIt()
    {
        var retryAfter = TimeSpan.FromMilliseconds(100);
        var uri = new Uri($"https://{EscalationTestRateLimitRule.Domain}/");
        var stopwatch = Stopwatch.StartNew();
        // Several requests in flight when the first 429 came back
        DomainRateLimiter.ReportThrottled(uri, retryAfter);
        DomainRateLimiter.ReportThrottled(uri, retryAfter);
        DomainRateLimiter.ReportThrottled(uri, retryAfter);
        await DomainRateLimiter.WaitAsync(uri, TestContext.Current.CancellationToken);

        Assert.True(stopwatch.Elapsed < retryAfter * 2 - TimeSpan.FromMilliseconds(20), $"Elapsed {stopwatch.Elapsed}");
    }

    [Fact]
    public async Task ASuccessResetsTheEscalation()
    {
        var retryAfter = TimeSpan.FromMilliseconds(100);
        var uri = new Uri($"https://{EscalationTestRateLimitRule.Domain}/");
        DomainRateLimiter.ReportThrottled(uri, retryAfter);
        await DomainRateLimiter.WaitAsync(uri, TestContext.Current.CancellationToken);
        DomainRateLimiter.ReportSuccess(uri);

        DomainRateLimiter.ReportThrottled(uri, retryAfter);
        var stopwatch = Stopwatch.StartNew();
        await DomainRateLimiter.WaitAsync(uri, TestContext.Current.CancellationToken);

        Assert.True(stopwatch.Elapsed < retryAfter * 2 - TimeSpan.FromMilliseconds(20), $"Elapsed {stopwatch.Elapsed}");
    }

    [Fact]
    public async Task ThrottlingDoesNothingWhenTheSiteTurnsBackoffOff()
    {
        Config.Instance.GetOrAddSiteConfig(NoBackoffTestRateLimitRule.Site).Overrides =
            new SettingsOverride { MaxBackoffSeconds = 0 };
        var url = $"https://{NoBackoffTestRateLimitRule.Domain}/";
        DomainRateLimiter.ReportThrottled(new Uri(url), TimeSpan.FromSeconds(5));

        var stopwatch = Stopwatch.StartNew();
        // Neither paused nor stretched: 2 per window still fit at once
        await DomainRateLimiter.WaitAsync(url, TestContext.Current.CancellationToken);
        await DomainRateLimiter.WaitAsync(url, TestContext.Current.CancellationToken);

        Assert.True(stopwatch.Elapsed < TestRateLimitRule.Window, $"Elapsed {stopwatch.Elapsed}");
    }

    [Fact]
    public async Task HandlerReportsTooManyRequests()
    {
        var pause = TimeSpan.FromMilliseconds(250);
        using var client = new HttpClient(new RateLimitingHandler(new StubHandler(() =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter = new RetryConditionHeaderValue(pause);
            return response;
        })));
        var url = $"https://{TestRateLimitRule.Domain}/";

        (await client.GetAsync(url, TestContext.Current.CancellationToken)).Dispose();
        var stopwatch = Stopwatch.StartNew();
        (await client.GetAsync(url, TestContext.Current.CancellationToken)).Dispose();

        Assert.True(stopwatch.Elapsed >= pause - TimeSpan.FromMilliseconds(20), $"Elapsed {stopwatch.Elapsed}");
    }

    private sealed class StubHandler(Func<HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                                                               CancellationToken cancellationToken)
        {
            var response = respond();
            response.RequestMessage = request;
            return Task.FromResult(response);
        }
    }
}
