using System.Text.Json;

namespace NicheImageRipper.SiteModules.Modules.PmvHaven.Models;

/// <summary>
///     Result of the site's speech or caption moderation scan
/// </summary>
public sealed class PmvHavenContentScan
{
    public string Status { get; init; } = "";
    public List<JsonElement> FlagsByCategory { get; init; } = [];
    public List<JsonElement> Flags { get; init; } = [];

    /// <summary>
    ///     Only present on speech scans
    /// </summary>
    public List<JsonElement>? Transcript { get; init; }
}
