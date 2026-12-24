using NicheImageRipper.Sdk.SiteParsing;

namespace NicheImageRipper.SiteModules.Modules.Hitomi;

/// <summary>hitomi's image CDN only serves requests that come from hitomi.la.</summary>
public sealed class HitomiLinkRule : ISiteLinkRule
{
    public string RuleName => "hitomi";

    public bool Matches(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
        uri.Host.EndsWith("." + HitomiClient.DefaultCdnDomain, StringComparison.OrdinalIgnoreCase);

    public SiteLinkInfo Resolve(string url) => new(url, Referer: HitomiClient.Referer);
}
