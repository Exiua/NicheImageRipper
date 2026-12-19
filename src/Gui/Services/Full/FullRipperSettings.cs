using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NicheImageRipper.Core.Enums;
using NicheImageRipper.Gui.Models;
using NicheImageRipper.Sdk.Configuration;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.SiteParsing;
using NicheImageRipper.Sdk.Utility;
using NicheImageRipper.Core.SiteParsing;

namespace NicheImageRipper.Gui.Services.Full;

public class FullRipperSettings : IRipperSettings
{
    private static GuiConfig Config => (GuiConfig) Sdk.Configuration.Config.Instance;

    public string UserAgent
    {
        get => Config.UserAgent;
        set => Config.UserAgent = value;
    }

    public string SavePath
    {
        get => Config.SavePath;
        set => Config.SavePath = value;
    }

    public FilenameScheme FilenameScheme
    {
        get => Config.FilenameScheme;
        set => Config.FilenameScheme = value;
    }

    public UnzipProtocol UnzipProtocol
    {
        get => Config.UnzipProtocol;
        set => Config.UnzipProtocol = value;
    }

    public bool RemoveDuplicates
    {
        get => Config.PostDownloadAction.FileLevel.RemoveDuplicates;
        set => Config.PostDownloadAction.FileLevel.RemoveDuplicates = value;
    }

    public bool RunPostProcessScript
    {
        get => Config.PostDownloadAction.DirectoryLevel.RunPostProcessScript;
        set => Config.PostDownloadAction.DirectoryLevel.RunPostProcessScript = value;
    }

    public int MaxRetries
    {
        get => Config.MaxRetries;
        set => Config.MaxRetries = value;
    }

    public int MaxConcurrentRips
    {
        get => Config.MaxConcurrentRips;
        set => Config.MaxConcurrentRips = value;
    }

    public int RetryDelay
    {
        get => Config.RetryDelay;
        set => Config.RetryDelay = value;
    }

    public int MaxBackoffSeconds
    {
        get => Config.MaxBackoffSeconds;
        set => Config.MaxBackoffSeconds = value;
    }

    public bool SkipFailedDownloads
    {
        get => Config.SkipFailedDownloads;
        set => Config.SkipFailedDownloads = value;
    }

    public bool SaveUnfinishedUrls
    {
        get => Config.SaveUnfinishedUrls;
        set => Config.SaveUnfinishedUrls = value;
    }

    public ReRipBehavior ReRipBehavior
    {
        get => Config.ReRipBehavior;
        set => Config.ReRipBehavior = value;
    }

    public QueueCompletionAction QueueCompletionAction
    {
        get => Config.QueueCompletionAction;
        set => Config.QueueCompletionAction = value;
    }

    public GalleryUpdateMode GalleryUpdateMode
    {
        get => Config.GalleryUpdateMode;
        set => Config.GalleryUpdateMode = value;
    }

    public SubParserOverrideMode SubParserOverrides
    {
        get => Config.SubParserOverrides;
        set => Config.SubParserOverrides = value;
    }

    public string FlareSolverrUri
    {
        get => Config.FlareSolverrUri;
        set => Config.FlareSolverrUri = value;
    }

    public bool CloseFlareSolverrSession
    {
        get => Config.CloseFlareSolverrSession;
        set => Config.CloseFlareSolverrSession = value;
    }

    public string CSWebDriverUri
    {
        get => Config.CSWebDriverUri;
        set => Config.CSWebDriverUri = value;
    }

    public FfmpegSource FfmpegSource
    {
        get => Config.FfmpegSource;
        set
        {
            Config.FfmpegSource = value;
            FfmpegProvider.EnsureInBackground();
        }
    }

    public string FfmpegPath
    {
        get => Config.FfmpegPath;
        set
        {
            Config.FfmpegPath = value;
            FfmpegProvider.EnsureInBackground();
        }
    }

    public IReadOnlyDictionary<string, SiteConfig> Sites => Config.Sites;

    public void SetSites(IReadOnlyDictionary<string, SiteConfig> sites)
    {
        // The setter re-wraps with a case-insensitive comparer
        Config.Sites = new Dictionary<string, SiteConfig>(sites, StringComparer.OrdinalIgnoreCase);
    }

    public IReadOnlyList<SkipRule> SkipRules => Config.SkipRules;

    public void SetSkipRules(IReadOnlyList<SkipRule> rules)
    {
        Config.SkipRules = rules.ToList();
    }

    public Task<IReadOnlyList<string>> GetKnownSiteNames(CancellationToken cancellationToken = default)
    {
        return Task.FromResult<IReadOnlyList<string>>(Core.NicheImageRipper.GetParserNames());
    }

    public Task<IReadOnlyDictionary<string, GalleryUpdateSupport>> GetGalleryUpdateSupport(
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult<IReadOnlyDictionary<string, GalleryUpdateSupport>>(
            Core.NicheImageRipper.GetGalleryUpdateSupport());
    }

    public Task<IReadOnlyDictionary<string, SiteSettingsSchema>> GetSiteSettingsSchemas(
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult<IReadOnlyDictionary<string, SiteSettingsSchema>>(
            Core.NicheImageRipper.GetSiteSettingsSchemas());
    }

    public IReadOnlyDictionary<string, ISiteLoginHandler> GetSiteLoginHandlers()
    {
        var handlers = new Dictionary<string, ISiteLoginHandler>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in HtmlParserFactory.ParserNames)
        {
            if (IInteractiveLoginHtmlParser.For(HtmlParserFactory.ResolveType(name)) is { } handler)
            {
                handlers[name] = handler;
            }
        }

        return handlers;
    }
}
