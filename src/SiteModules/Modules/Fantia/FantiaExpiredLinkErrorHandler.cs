using System.Net;
using System.Text;
using System.Text.Json;
using System.Web;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Exceptions;
using NicheImageRipper.Sdk.FileDownloading;

namespace NicheImageRipper.SiteModules.Modules.Fantia;

/// <summary>
///     Fantia's photo links are signed CloudFront URLs that expire soon after parsing. A 403 on one whose signature
///     has run out means the links need refreshing (<see cref="FantiaParser.UpdateLinks"/>), not that the file is
///     off limits.
/// </summary>
/// <remarks>
///     Each URL is only refreshed once: if a link is still expired afterwards (e.g. its post was deleted), the 403 is
///     handled like any other, so the rip can't keep refreshing the same link.
/// </remarks>
public sealed class FantiaExpiredLinkErrorHandler : IDownloadErrorHandler
{
    private readonly HashSet<string> _refreshedUrls = [];
    private readonly Lock _lock = new();

    public bool AppliesTo(HttpStatusCode statusCode, string url, FileLink link, DownloadContext context)
    {
        if (statusCode != HttpStatusCode.Forbidden || context.SiteName != FantiaParser.ParserName ||
            !IsExpired(url, DateTimeOffset.UtcNow))
        {
            return false;
        }

        lock (_lock)
        {
            return !_refreshedUrls.Contains(url);
        }
    }

    public Task<DownloadResult> HandleAsync(HttpResponseMessage response, string url, FileLink link,
                                            bool generatingManually, DownloadContext context,
                                            CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            _refreshedUrls.Add(url);
        }

        context.Logger.Information("Fantia link expired, refreshing links...");
        throw new UrlExpiredException(context.SiteName);
    }

    /// <summary>
    ///     Whether the CloudFront signature of <paramref name="url"/> ran out by <paramref name="now"/>, from its
    ///     <c>Expires</c> (canned policy) or <c>Policy</c> (custom policy) parameter. False for unsigned URLs.
    /// </summary>
    public static bool IsExpired(string url, DateTimeOffset now) =>
        GetExpiry(url) is { } expiry && expiry <= now;

    /// <summary>When the CloudFront signature of <paramref name="url"/> runs out, or null if it has none.</summary>
    public static DateTimeOffset? GetExpiry(string url)
    {
        var queryStart = url.IndexOf('?');
        if (queryStart < 0)
        {
            return null;
        }

        var query = HttpUtility.ParseQueryString(url[(queryStart + 1)..]);
        if (long.TryParse(query["Expires"], out var expires))
        {
            return DateTimeOffset.FromUnixTimeSeconds(expires);
        }

        return query["Policy"] is { } policy ? GetPolicyExpiry(policy) : null;
    }

    private static DateTimeOffset? GetPolicyExpiry(string policy)
    {
        try
        {
            // CloudFront's URL-safe base64 swaps + = / for - _ ~
            var base64 = policy.Replace('-', '+').Replace('_', '=').Replace('~', '/');
            using var document = JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(base64)));
            foreach (var statement in document.RootElement.GetProperty("Statement").EnumerateArray())
            {
                if (statement.TryGetProperty("Condition", out var condition) &&
                    condition.TryGetProperty("DateLessThan", out var dateLessThan) &&
                    dateLessThan.TryGetProperty("AWS:EpochTime", out var epochTime) &&
                    epochTime.TryGetInt64(out var seconds))
                {
                    return DateTimeOffset.FromUnixTimeSeconds(seconds);
                }
            }
        }
        catch (Exception e) when (e is FormatException or JsonException or KeyNotFoundException
                                      or InvalidOperationException)
        {
            // Not a policy we can read; treat the link as unsigned
        }

        return null;
    }
}
