namespace NHentaiApi.RateLimiting;

/// <summary>
/// Sliding-window limiter for one endpoint: a request may start only once it fits every one of the endpoint's
/// <see cref="RateLimit"/>s. Waiters go first-come, first-served. After a 429, <see cref="Pause"/> holds every
/// waiter back until the server's retry time.
/// </summary>
internal sealed class EndpointRateLimiter
{
    private readonly IReadOnlyList<RateLimit> _limits;
    private readonly TimeSpan _longestWindow;
    private readonly int _largestBudget;
    private readonly TimeProvider _time;

    // Start times of recent requests, oldest first
    private readonly Queue<long> _starts = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private long _pausedUntil;

    public EndpointRateLimiter(IReadOnlyList<RateLimit> limits, TimeProvider? time = null)
    {
        if (limits.Count == 0 || limits.Any(limit => limit.Requests < 1 || limit.Window <= TimeSpan.Zero))
        {
            throw new ArgumentException("Needs at least one limit, each with a request per positive window.",
                nameof(limits));
        }

        _limits = limits;
        _longestWindow = limits.Max(limit => limit.Window);
        _largestBudget = limits.Max(limit => limit.Requests);
        _time = time ?? TimeProvider.System;
    }

    public async Task WaitAsync(CancellationToken cancellationToken = default)
    {
        // Holding the gate while delaying keeps waiters in arrival order
        await _gate.WaitAsync(cancellationToken);
        try
        {
            while (true)
            {
                var wait = GetWait(_time.GetTimestamp());
                if (wait <= TimeSpan.Zero)
                {
                    _starts.Enqueue(_time.GetTimestamp());
                    return;
                }

                await Task.Delay(wait, _time, cancellationToken);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Holds requests back for <paramref name="duration"/>, e.g. a 429's Retry-After. Overlapping pauses keep the
    /// later end.
    /// </summary>
    public void Pause(TimeSpan duration)
    {
        var until = _time.GetTimestamp() + (long)(duration.TotalSeconds * _time.TimestampFrequency);
        long current;
        do
        {
            current = Interlocked.Read(ref _pausedUntil);
            if (current >= until)
            {
                return;
            }
        } while (Interlocked.CompareExchange(ref _pausedUntil, until, current) != current);
    }

    private TimeSpan GetWait(long now)
    {
        var pausedUntil = Interlocked.Read(ref _pausedUntil);
        if (pausedUntil > now)
        {
            return _time.GetElapsedTime(now, pausedUntil);
        }

        while (_starts.Count > 0 &&
               (_starts.Count > _largestBudget || _time.GetElapsedTime(_starts.Peek(), now) >= _longestWindow))
        {
            _starts.Dequeue();
        }

        var wait = TimeSpan.Zero;
        foreach (var limit in _limits)
        {
            if (_starts.Count < limit.Requests)
            {
                continue;
            }

            // The window is full until the oldest of the last Requests starts leaves it
            var oldest = _starts.ElementAt(_starts.Count - limit.Requests);
            var remaining = limit.Window - _time.GetElapsedTime(oldest, now);
            if (remaining > wait)
            {
                wait = remaining;
            }
        }

        return wait;
    }
}
