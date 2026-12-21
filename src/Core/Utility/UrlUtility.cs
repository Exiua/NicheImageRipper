using NicheImageRipper.Core.SiteParsing;
using NicheImageRipper.Sdk.Exceptions;
using Serilog;

namespace NicheImageRipper.Core.Utility;

public static partial class UrlUtility
{
    private static readonly ILogger Logger = Log.ForContext(typeof(UrlUtility));

    /// <summary>
    ///     Check the url to make sure it is from valid site
    /// </summary>
    /// <param name = "givenUrl">Url to validate</param>
    /// <returns>True if url is for a supported site</returns>
    public static bool UrlCheck(string givenUrl)
    {
        var parsedUri = new Uri(givenUrl);
        var baseUrl = $"{parsedUri.Scheme}://{parsedUri.Host}/";
        Logger.Debug("Checking URL: {Url} | {BaseUrl}", givenUrl.Trim(), baseUrl);
        return HtmlParserFactory.SupportedUrls.Contains(baseUrl) ||
               HtmlParserFactory.WildcardSubdomainHosts.Any(host =>
                   parsedUri.Host.EndsWith("." + host, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     Extracts the site-check domain and referer for a URL, applying the known per-site referer overrides.
    ///     Does not enforce the production site whitelist — see <see cref = "SiteCheck"/> for that.
    /// </summary>
    internal static string ExtractDomainAndSetReferer(string givenUrl, Dictionary<string, string> requestHeaders)
    {
        var host = new Uri(givenUrl).Host;
        requestHeaders["referer"] = $"https://{host}/";
        var domainParts = host.Split('.');

        var labelsToKeep = HtmlParserFactory.SubdomainSignificantSuffixes
                                            .Where(kvp => host.EndsWith(kvp.Key))
                                            .Select(kvp => kvp.Value)
                                            .DefaultIfEmpty(2)
                                            .Max();
        var domain = domainParts[^Math.Min(labelsToKeep, domainParts.Length)];

        var refererOverride = HtmlParserFactory.RefererOverridesBySuffix
                                               .Where(kvp => host.EndsWith(kvp.Key))
                                               .OrderByDescending(kvp => kvp.Key.Length)
                                               .Select(string? (kvp) => kvp.Value)
                                               .FirstOrDefault();

        if (refererOverride is not null)
        {
            requestHeaders["referer"] = refererOverride;
        }

        return domain;
    }

    /// <summary>
    ///     The site name a URL's parser goes by (e.g. "patreon"), or null if the URL can't be parsed.
    /// </summary>
    public static string? ExtractSiteName(string givenUrl)
    {
        try
        {
            return ExtractDomainAndSetReferer(givenUrl, new Dictionary<string, string>());
        }
        catch (UriFormatException)
        {
            return null;
        }
    }

    /// <summary>
    ///     Whether downloads for this URL's site must omit the referer header entirely
    ///     (see <see cref="NicheImageRipper.Sdk.SiteParsing.INoDownloadRefererHtmlParser"/>).
    /// </summary>
    public static bool OmitsDownloadReferer(string givenUrl)
    {
        var host = new Uri(givenUrl).Host;
        return HtmlParserFactory.NoDownloadRefererHosts.Any(suffix =>
            host.Equals(suffix, StringComparison.OrdinalIgnoreCase) ||
            host.EndsWith("." + suffix, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     Check the site and return the domain and delay between requests. Also sets the referer header
    /// </summary>
    /// <param name = "givenUrl">Url to check</param>
    /// <param name = "requestHeaders">Request headers to modify</param>
    /// <returns>Domain and delay between requests</returns>
    /// <exception cref = "RipperException">If the site is not supported</exception>
    public static (string, float) SiteCheck(string givenUrl, Dictionary<string, string> requestHeaders)
    {
        if (!UrlCheck(givenUrl))
        {
            throw new RipperException($"Not a supported site: {givenUrl}");
        }

        var domain = ExtractDomainAndSetReferer(givenUrl, requestHeaders);
        return (domain, 0.2f);
    }

    /// <summary>
    ///     Extracts the base URL by trimming everything after the last '/'
    /// </summary>
    /// <param name = "url">The full URL to trim</param>
    /// <returns>The base URL</returns>
    public static string TrimUrl(string url)
    {
        var qs = url.IndexOf('?');
        var queryStart = qs == -1 ? url.Length - 1 : qs;
        Logger.Debug("QueryStart: {QueryStart}, Length: {Length}", queryStart, url.Length);
        return url[..(url.LastIndexOf('/', queryStart) + 1)];
    }
}