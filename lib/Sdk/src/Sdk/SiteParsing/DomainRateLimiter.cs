using System.Diagnostics;
using NicheImageRipper.Sdk.Configuration;
using Serilog;

namespace NicheImageRipper.Sdk.SiteParsing;

/// <summary>
///     Process-wide per-domain request throttling from the loaded <see cref="IRateLimitRule"/>s. Awaited before HTTP
///     requests (via <see cref="RateLimitingHandler"/>) and browser navigation, so concurrent rips share one budget per
///     site. Rules live in Core and in site modules; Core refreshes the list once modules have loaded.
/// </summary>
public static class DomainRateLimiter
{
    private static readonly ILogger Logger = Log.ForContext(typeof(DomainRateLimiter));

    /// <summary>(domain, limiter) pairs, longest domain first so the most specific rule wins.</summary>
    private static IReadOnlyList<(string Domain, SlidingWindowLimiter Limiter)> _limiters = BuildLimiters();

    /// <summary>Re-scans loaded assemblies; called by Core after loading site modules. Resets all budgets.</summary>
    internal static void Refresh() => _limiters = BuildLimiters();

    private static List<(string, SlidingWindowLimiter)> BuildLimiters()
    {
        var limiters = new List<(string Domain, SlidingWindowLimiter Limiter)>();
        foreach (var rule in DomainRules.Discover<IRateLimitRule>())
        {
            if (rule.MaxRequests < 1 || rule.Interval <= TimeSpan.Zero)
            {
                Logger.Warning("Ignoring rate limit rule {Rule}: needs at least 1 request per positive interval",
                    rule.GetType().Name);
                continue;
            }

            // One limiter per rule, so all of its domains draw from the same budget
            var limiter = new SlidingWindowLimiter(rule.MaxRequests, rule.Interval, rule.SiteName);
            limiters.AddRange(rule.Domains.Select(domain => (domain.ToLowerInvariant(), limiter)));
        }

        foreach (var duplicate in limiters.GroupBy(l => l.Domain).Where(g => g.Count() > 1))
        {
            // Same domain claimed twice is a module bug; the first one found wins
            Logger.Warning("Multiple rate limit rules claim {Domain}; using the first", duplicate.Key);
        }

        return limiters.OrderByDescending(l => l.Domain.Length).ToList();
    }

    /// <summary>Waits until a request to <paramref name="url"/> fits its domain's budget; returns at once if no rule matches.</summary>
    public static Task WaitAsync(string url, CancellationToken cancellationToken = default) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri)
            ? WaitAsync(uri, cancellationToken)
            : Task.CompletedTask;

    /// <inheritdoc cref="WaitAsync(string, CancellationToken)"/>
    public static Task WaitAsync(Uri uri, CancellationToken cancellationToken = default) =>
        FindLimiter(uri) is var (domain, limiter)
            ? limiter.WaitAsync(domain, cancellationToken)
            : Task.CompletedTask;

    /// <summary>
    ///     Slows <paramref name="uri"/>'s domain down after the server answered 429 Too Many Requests: pauses it for
    ///     <paramref name="retryAfter"/> (or one backed-off interval) and doubles its interval, both capped by the
    ///     max backoff setting (<see cref="GeneralConfig.GetMaxBackoff"/>). Does nothing if no rule matches or the
    ///     site's backoff is off.
    /// </summary>
    public static void ReportThrottled(Uri uri, TimeSpan? retryAfter = null)
    {
        if (FindLimiter(uri) is var (domain, limiter))
        {
            limiter.Throttled(domain, retryAfter);
        }
    }

    /// <summary>Records a successful response for <paramref name="uri"/>'s domain, so a backed-off interval recovers.</summary>
    public static void ReportSuccess(Uri uri)
    {
        if (FindLimiter(uri) is var (domain, limiter))
        {
            limiter.Succeeded(domain);
        }
    }

    private static (string Domain, SlidingWindowLimiter Limiter)? FindLimiter(Uri uri)
    {
        var host = uri.Host;
        foreach (var entry in _limiters)
        {
            if (DomainRules.HostMatches(host, entry.Domain))
            {
                return entry;
            }
        }

        return null;
    }

    /// <summary>
    ///     Allows at most <c>maxRequests</c> starts in any <c>interval</c>-long window; waiters go first-come, first-served.
    ///     429s stretch the interval (see <see cref="Throttled"/>); runs of successes shrink it back.
    /// </summary>
    /// <param name="siteName">Parser name whose site settings may override the max backoff.</param>
    private sealed class SlidingWindowLimiter(int maxRequests, TimeSpan interval, string? siteName)
    {
        /// <summary>Furthest the interval can be stretched by repeated 429s.</summary>
        private const int MaxBackoffMultiplier = 8;

        /// <summary>Consecutive successes needed to halve the backoff.</summary>
        private const int RecoveryStreak = 10;

        private readonly Queue<long> _starts = new();
        private readonly SemaphoreSlim _gate = new(1, 1);

        // Backoff state is updated from responses while a waiter may hold _gate, so it has its own lock
        private readonly Lock _backoffLock = new();
        private int _multiplier = 1;
        private int _successStreak;
        private long _blockedUntil;

        public async Task WaitAsync(string domain, CancellationToken cancellationToken)
        {
            // Holding the gate while delaying keeps waiters in arrival order
            await _gate.WaitAsync(cancellationToken);
            try
            {
                while (true)
                {
                    TimeSpan effectiveInterval;
                    long blockedUntil;
                    lock (_backoffLock)
                    {
                        effectiveInterval = interval * _multiplier;
                        blockedUntil = _blockedUntil;
                    }

                    var now = Stopwatch.GetTimestamp();
                    if (blockedUntil > now)
                    {
                        var pause = Stopwatch.GetElapsedTime(now, blockedUntil);
                        Logger.Debug("{Domain} is throttled; waiting {Wait}", domain, pause);
                        await Task.Delay(pause, cancellationToken);
                        continue;
                    }

                    while (_starts.Count > 0 && Stopwatch.GetElapsedTime(_starts.Peek(), now) >= effectiveInterval)
                    {
                        _starts.Dequeue();
                    }

                    if (_starts.Count < maxRequests)
                    {
                        _starts.Enqueue(now);
                        return;
                    }

                    var wait = effectiveInterval - Stopwatch.GetElapsedTime(_starts.Peek(), now);
                    Logger.Debug("Rate limit reached for {Domain}; waiting {Wait}", domain, wait);
                    await Task.Delay(wait, cancellationToken);
                }
            }
            finally
            {
                _gate.Release();
            }
        }

        public void Throttled(string domain, TimeSpan? retryAfter)
        {
            // Read on each 429 so settings changes apply to running rips
            var maxBackoff = Config.Instance.GetMaxBackoff(siteName);
            lock (_backoffLock)
            {
                _successStreak = 0;
                if (maxBackoff <= TimeSpan.Zero)
                {
                    // Backoff may have been turned off while stretched, so drop back to the rule's own pace
                    _multiplier = 1;
                    Logger.Warning("{Domain} returned 429; backoff is off, not slowing down", domain);
                    return;
                }

                // A stretched interval never exceeds the cap either (but never goes below the rule's own interval)
                var maxMultiplier = Math.Clamp((int)(maxBackoff / interval), 1, MaxBackoffMultiplier);
                _multiplier = Math.Min(_multiplier * 2, maxMultiplier);

                var pause = retryAfter is { } requested && requested > TimeSpan.Zero
                    ? requested
                    : interval * _multiplier;
                if (pause > maxBackoff)
                {
                    pause = maxBackoff;
                }

                var until = Stopwatch.GetTimestamp() + (long)(pause.TotalSeconds * Stopwatch.Frequency);
                _blockedUntil = Math.Max(_blockedUntil, until);
                Logger.Warning("{Domain} returned 429; pausing for {Pause}, interval now {Multiplier}x", domain, pause,
                    _multiplier);
            }
        }

        public void Succeeded(string domain)
        {
            lock (_backoffLock)
            {
                if (_multiplier == 1 || ++_successStreak < RecoveryStreak)
                {
                    return;
                }

                _multiplier /= 2;
                _successStreak = 0;
                Logger.Debug("Rate limit backoff for {Domain} easing; interval now {Multiplier}x", domain, _multiplier);
            }
        }
    }
}
