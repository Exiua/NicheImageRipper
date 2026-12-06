using System.Text.Json.Serialization;
using NicheImageRipper.Sdk.Configuration;
using NicheImageRipper.SiteModules.Modules.Comix.Models;

namespace NicheImageRipper.SiteModules.Modules.Comix;

/// <summary>
///     Comix settings, read from the <c>comix</c> site config's Custom JSON, e.g.
///     <c>{ "Series": [{ "Series": "abc12", "Groups": ["Violet Scans", "307"], "Fallback": "Skip" }] }</c>.
/// </summary>
public class ComixSettings
{
    [SiteSetting("Series groups", ItemLabel = "Series",
        Description = "Scanlation groups to download specific series from. Series without an entry take each " +
                      "chapter from whichever group fits best.")]
    public List<ComixSeriesGroups> Series { get; set; } = [];

    /// <summary>The entry for the title, or null when it has none (the last entry wins on duplicates).</summary>
    public ComixSeriesGroups? For(string mangaId) => Series.LastOrDefault(s => s.Matches(mangaId));
}

public class ComixSeriesGroups
{
    [SiteSetting("Series",
        Description = "The title's URL, or its id: abc12 for https://comix.to/title/abc12-some-name")]
    public string Series { get; set; } = "";

    [SiteSetting("Allowed groups",
        Description = "Names or ids of the groups whose uploads may be downloaded, e.g. Violet Scans or 307. Also " +
                      "matches the uploader's name for uploads without a group.")]
    public List<string> Groups { get; set; } = [];

    [SiteSetting("When no allowed group has a chapter")]
    public ComixGroupFallback Fallback { get; set; } = ComixGroupFallback.AnyGroup;

    /// <summary>The title id this entry is for: the id itself, or the one in a title or chapter URL.</summary>
    [JsonIgnore]
    public string MangaId
    {
        get
        {
            var series = Series.Trim();
            return ComixParser.ComixUrl.Parse(series)?.MangaId ?? series.Split('-')[0];
        }
    }

    public bool Matches(string mangaId) =>
        MangaId != "" && string.Equals(MangaId, mangaId, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    ///     Whether the upload is from an allowed group: by group id for numeric entries, otherwise by group (or,
    ///     without a group, uploader) name. An entry without any groups allows everything.
    /// </summary>
    public bool Allows(ComixChapter chapter)
    {
        var groups = Groups.Select(g => g.Trim()).Where(g => g != "").ToList();
        return groups.Count == 0 || groups.Any(entry => int.TryParse(entry, out var id)
            ? chapter.Group?.Id == id
            : string.Equals(entry, (chapter.Group ?? chapter.Creator)?.Name?.Trim(),
                StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>What to do with a chapter that no allowed group uploaded.</summary>
public enum ComixGroupFallback
{
    /// <summary>Take the chapter from another group, picked the same way as for series without settings.</summary>
    AnyGroup,

    /// <summary>Leave the chapter out.</summary>
    Skip,
}
