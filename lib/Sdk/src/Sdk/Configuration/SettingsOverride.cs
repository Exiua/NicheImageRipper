using System.Text.Json.Serialization;
using NicheImageRipper.Sdk.Enums;

namespace NicheImageRipper.Sdk.Configuration;

public class SettingsOverride
{
    public FilenameScheme FilenameScheme { get; set; } = FilenameScheme.Original;

    /// <summary>Overrides <see cref="GeneralConfig.GalleryUpdateMode"/> for this site; null uses the global setting.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public GalleryUpdateMode? GalleryUpdateMode { get; set; }

    /// <summary>
    ///     Overrides an updatable parser's <see cref="SiteParsing.IUpdatableHtmlParser.DefaultUpdateStrategy"/>; null,
    ///     or a strategy the parser doesn't support, uses the parser's default.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public GalleryUpdateStrategy? GalleryUpdateStrategy { get; set; }

    /// <summary>
    ///     Overrides <see cref="GeneralConfig.MaxBackoffSeconds"/> for this site; null uses the global setting, 0 turns
    ///     backoff off.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? MaxBackoffSeconds { get; set; }

    /// <summary>
    ///     Smallest downloaded file accepted for this site, in bytes; null uses the site module's floor (1 KB unless it
    ///     declares one), 0 turns the floor off. Small files must still be a recognized media type.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? MinimumFileSize { get; set; }

    /// <summary>
    ///     Overrides <see cref="PostDownloadActionFileLevel.RemoveDuplicates"/> for this site; null uses the global
    ///     setting.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? RemoveDuplicates { get; set; }

    /// <summary>
    ///     Overrides <see cref="PostDownloadActionDirectoryLevel.RunPostProcessScript"/> for this site; null uses the
    ///     global setting.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? RunPostProcessScript { get; set; }
}
