using NicheImageRipper.Sdk.Configuration;

namespace NicheImageRipper.SiteModules.Modules.Fantia;

/// <summary>Fantia settings, read from the <c>fantia</c> site config's Custom JSON.</summary>
public class FantiaSettings
{
    [SiteSetting("Request interval (seconds)",
        Description = "Minimum time between requests to Fantia. Each post is one request, so 1 second means about a " +
                      "minute per 60 posts. Requests slow down on their own after Fantia rate limits them, and " +
                      "speed back up to this after a run of successful requests.")]
    public double RequestIntervalSeconds { get; set; } = 1;

    /// <summary>The interval as a <see cref="TimeSpan"/>; negative values count as no interval.</summary>
    public TimeSpan RequestInterval => TimeSpan.FromSeconds(Math.Max(0, RequestIntervalSeconds));
}
