using NicheImageRipper.Sdk.SiteParsing;
using NicheImageRipper.Sdk.Utility;

namespace NicheImageRipper.SiteModules.Modules.DotParty;

public sealed class PawchiveUserAgentRule : IUserAgentRule
{
    public IReadOnlyList<string> Domains { get; } = ["pawchive.pw", "file.pawchive.pw"];
    public string UserAgent => AppUserAgent.Name;
}