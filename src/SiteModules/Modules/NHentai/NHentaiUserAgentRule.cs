using NicheImageRipper.Sdk.SiteParsing;

namespace NicheImageRipper.SiteModules.Modules.NHentai;

/// <summary>
///     Identifies as the app, not a browser, to nhentai (API and CDN). The API docs ask for
///     <c>AppName/version (contact or project URL)</c>.
/// </summary>
public sealed class NHentaiUserAgentRule : IUserAgentRule
{
    public IReadOnlyList<string> Domains => ["nhentai.net"];
    public string UserAgent => "NicheImageRipper (+https://github.com/Exiua/NicheImageRipper)";
}
