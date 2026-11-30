namespace NHentaiApi.RateLimiting;

/// <summary>
/// At most <see cref="Requests"/> requests may start in any <see cref="Window"/>-long window.
/// </summary>
public readonly record struct RateLimit(int Requests, TimeSpan Window)
{
    public static RateLimit PerMinute(int requests) => new(requests, TimeSpan.FromMinutes(1));

    public static RateLimit PerMinutes(int requests, int minutes) => new(requests, TimeSpan.FromMinutes(minutes));
}
