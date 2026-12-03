using NicheImageRipper.Sdk.SiteParsing;

namespace NicheImageRipper.SiteModules.Modules.NHentai;

/// <summary>
///     Paces image downloads from the nhentai CDN. The API docs give no number for the CDN, only that sustained rates
///     well beyond normal browsing get the client temporarily banned and that a 429 is a backoff signal, so this keeps
///     a reader-like pace and lets <see cref="DomainRateLimiter"/> back off further on 429s. The CDN servers come from
///     the API and must not be hardcoded, so the rule covers every nhentai.net subdomain. API calls don't go through
///     this rule: <c>NHentaiClient</c> paces them per endpoint itself.
/// </summary>
public sealed class NHentaiRateLimitRule : IRateLimitRule
{
    public IReadOnlyList<string> Domains { get; } = ["nhentai.net"];
    public int MaxRequests => 4;
    public TimeSpan Interval { get; } = TimeSpan.FromSeconds(1);
    public string SiteName => NHentaiParser.ParserName;
}
