using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NicheImageRipper.Core.Enums;
using NicheImageRipper.Sdk.Configuration;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.SiteParsing;

namespace NicheImageRipper.Gui.Services;

public interface IRipperSettings : IAsyncInitialization
{
    public string UserAgent { get; set; }
    public string SavePath { get; set; }
    public FilenameScheme FilenameScheme { get; set; }
    public UnzipProtocol UnzipProtocol { get; set; }
    public bool RemoveDuplicates { get; set; }
    public bool RunPostProcessScript { get; set; }
    public int MaxRetries { get; set; }
    /// <summary>How many URLs rip at once; URLs of the same site never do.</summary>
    public int MaxConcurrentRips { get; set; }
    public int RetryDelay { get; set; }
    public int MaxBackoffSeconds { get; set; }
    public bool SkipFailedDownloads { get; set; }
    public bool SaveUnfinishedUrls { get; set; }
    public ReRipBehavior ReRipBehavior { get; set; }
    public QueueCompletionAction QueueCompletionAction { get; set; }
    public GalleryUpdateMode GalleryUpdateMode { get; set; }
    public SubParserOverrideMode SubParserOverrides { get; set; }
    public string FlareSolverrUri { get; set; }
    public bool CloseFlareSolverrSession { get; set; }
    public string CSWebDriverUri { get; set; }
    /// <summary>Where ffmpeg comes from; changing it (or <see cref="FfmpegPath"/>) re-checks, downloading if needed.</summary>
    public FfmpegSource FfmpegSource { get; set; }
    /// <summary>The ffmpeg executable or its folder, for the System source; empty means PATH.</summary>
    public string FfmpegPath { get; set; }

    /// <summary>Current per-site configs keyed by parser name. Treat as read-only; use <see cref="SetSites"/>.</summary>
    public IReadOnlyDictionary<string, SiteConfig> Sites { get; }

    /// <summary>Replaces all per-site configs; sites missing from <paramref name="sites"/> are removed.</summary>
    public void SetSites(IReadOnlyDictionary<string, SiteConfig> sites);

    /// <summary>Current skip rules. Treat as read-only; use <see cref="SetSkipRules"/>.</summary>
    public IReadOnlyList<SkipRule> SkipRules { get; }

    /// <summary>Replaces all skip rules.</summary>
    public void SetSkipRules(IReadOnlyList<SkipRule> rules);

    /// <summary>Parser names that can be given a site config.</summary>
    public Task<IReadOnlyList<string>> GetKnownSiteNames(CancellationToken cancellationToken = default);

    /// <summary>The update strategies of every updatable site, keyed by parser name.</summary>
    public Task<IReadOnlyDictionary<string, GalleryUpdateSupport>> GetGalleryUpdateSupport(
        CancellationToken cancellationToken = default);

    /// <summary>The custom settings schema of every site that declares one, keyed by parser name.</summary>
    public Task<IReadOnlyDictionary<string, SiteSettingsSchema>> GetSiteSettingsSchemas(
        CancellationToken cancellationToken = default);

    /// <summary>
    ///     The login handler of every site that can be logged in to ahead of a rip, keyed by parser name. Empty when the
    ///     sites run elsewhere (thin client), since the login prompts can only be shown where they run.
    /// </summary>
    public IReadOnlyDictionary<string, ISiteLoginHandler> GetSiteLoginHandlers();
}
