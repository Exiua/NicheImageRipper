using NicheImageRipper.Sdk.SiteParsing;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NicheImageRipper.Core.Enums;
using NicheImageRipper.Sdk.Configuration;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using Config = NicheImageRipper.Service.Models.Configs.Config;

namespace NicheImageRipper.Gui.Services.Thin;

public class ThinRipperSettings : IRipperSettings
{
    private readonly IBackendConnector _backendConnector;

    private GeneralConfig _config = new();
    private bool _initialized;
    private bool _loading;

    public ThinRipperSettings(IBackendConnector backendConnector)
    {
        _backendConnector = backendConnector;
    }

    public string UserAgent
    {
        get => _config.UserAgent;
        set => Set(_config.UserAgent, value, v => _config.UserAgent = v, v => new Config { UserAgent = v });
    }

    public string SavePath
    {
        get => _config.SavePath;
        set => Set(_config.SavePath, value, v => _config.SavePath = v, v => new Config { SavePath = v });
    }

    public FilenameScheme FilenameScheme
    {
        get => _config.FilenameScheme;
        set => Set(_config.FilenameScheme, value, v => _config.FilenameScheme = v,
            v => new Config { FilenameScheme = v });
    }

    public UnzipProtocol UnzipProtocol
    {
        get => _config.UnzipProtocol;
        set => Set(_config.UnzipProtocol, value, v => _config.UnzipProtocol = v,
            v => new Config { UnzipProtocol = v });
    }

    // PostDownloadAction is patched as a whole object, so send the full current value
    public bool RemoveDuplicates
    {
        get => _config.PostDownloadAction.FileLevel.RemoveDuplicates;
        set => Set(RemoveDuplicates, value, v => _config.PostDownloadAction.FileLevel.RemoveDuplicates = v,
            _ => new Config { PostDownloadAction = _config.PostDownloadAction });
    }

    public bool RunPostProcessScript
    {
        get => _config.PostDownloadAction.DirectoryLevel.RunPostProcessScript;
        set => Set(RunPostProcessScript, value,
            v => _config.PostDownloadAction.DirectoryLevel.RunPostProcessScript = v,
            _ => new Config { PostDownloadAction = _config.PostDownloadAction });
    }

    public int MaxRetries
    {
        get => _config.MaxRetries;
        set => Set(_config.MaxRetries, value, v => _config.MaxRetries = v, v => new Config { MaxRetries = v });
    }

    public int MaxConcurrentRips
    {
        get => _config.MaxConcurrentRips;
        set => Set(_config.MaxConcurrentRips, value, v => _config.MaxConcurrentRips = v,
            v => new Config { MaxConcurrentRips = v });
    }

    public int RetryDelay
    {
        get => _config.RetryDelay;
        set => Set(_config.RetryDelay, value, v => _config.RetryDelay = v, v => new Config { RetryDelay = v });
    }

    public int MaxBackoffSeconds
    {
        get => _config.MaxBackoffSeconds;
        set => Set(_config.MaxBackoffSeconds, value, v => _config.MaxBackoffSeconds = v,
            v => new Config { MaxBackoffSeconds = v });
    }

    public bool SkipFailedDownloads
    {
        get => _config.SkipFailedDownloads;
        set => Set(_config.SkipFailedDownloads, value, v => _config.SkipFailedDownloads = v,
            v => new Config { SkipFailedDownloads = v });
    }

    public bool SaveUnfinishedUrls
    {
        get => _config.SaveUnfinishedUrls;
        set => Set(_config.SaveUnfinishedUrls, value, v => _config.SaveUnfinishedUrls = v,
            v => new Config { SaveUnfinishedUrls = v });
    }

    public ReRipBehavior ReRipBehavior
    {
        get => _config.ReRipBehavior;
        set => Set(_config.ReRipBehavior, value, v => _config.ReRipBehavior = v, v => new Config { ReRipBehavior = v });
    }

    public QueueCompletionAction QueueCompletionAction
    {
        get => _config.QueueCompletionAction;
        set => Set(_config.QueueCompletionAction, value, v => _config.QueueCompletionAction = v,
            v => new Config { QueueCompletionAction = v });
    }

    public GalleryUpdateMode GalleryUpdateMode
    {
        get => _config.GalleryUpdateMode;
        set => Set(_config.GalleryUpdateMode, value, v => _config.GalleryUpdateMode = v,
            v => new Config { GalleryUpdateMode = v });
    }

    public SubParserOverrideMode SubParserOverrides
    {
        get => _config.SubParserOverrides;
        set => Set(_config.SubParserOverrides, value, v => _config.SubParserOverrides = v,
            v => new Config { SubParserOverrides = v });
    }

    public string FlareSolverrUri
    {
        get => _config.FlareSolverrUri;
        set => Set(_config.FlareSolverrUri, value, v => _config.FlareSolverrUri = v,
            v => new Config { FlareSolverrUri = v });
    }

    public bool CloseFlareSolverrSession
    {
        get => _config.CloseFlareSolverrSession;
        set => Set(_config.CloseFlareSolverrSession, value, v => _config.CloseFlareSolverrSession = v,
            v => new Config { CloseFlareSolverrSession = v });
    }

    public string CSWebDriverUri
    {
        get => _config.CSWebDriverUri;
        set => Set(_config.CSWebDriverUri, value, v => _config.CSWebDriverUri = v,
            v => new Config { CSWebDriverUri = v });
    }

    public FfmpegSource FfmpegSource
    {
        get => _config.FfmpegSource;
        set => Set(_config.FfmpegSource, value, v => _config.FfmpegSource = v,
            v => new Config { FfmpegSource = v });
    }

    public string FfmpegPath
    {
        get => _config.FfmpegPath;
        set => Set(_config.FfmpegPath, value, v => _config.FfmpegPath = v, v => new Config { FfmpegPath = v });
    }

    public IReadOnlyDictionary<string, SiteConfig> Sites => _config.Sites;

    public void SetSites(IReadOnlyDictionary<string, SiteConfig> sites)
    {
        // Null values tell the backend to remove that site
        var patch = new Dictionary<string, SiteConfig?>(StringComparer.OrdinalIgnoreCase);
        foreach (var removed in _config.Sites.Keys.Where(name => !sites.ContainsKey(name)))
        {
            patch[removed] = null;
        }

        foreach (var (name, site) in sites)
        {
            patch[name] = site;
        }

        _config.Sites = new Dictionary<string, SiteConfig>(sites, StringComparer.OrdinalIgnoreCase);
        UpdateRemoteConfig(new Config { Sites = patch });
    }

    public IReadOnlyList<SkipRule> SkipRules => _config.SkipRules;

    public void SetSkipRules(IReadOnlyList<SkipRule> rules)
    {
        _config.SkipRules = rules.ToList();
        UpdateRemoteConfig(new Config { SkipRules = _config.SkipRules });
    }

    public async Task<IReadOnlyList<string>> GetKnownSiteNames(CancellationToken cancellationToken = default)
    {
        if (!_initialized)
        {
            return _config.Sites.Keys.ToList();
        }

        return await _backendConnector.GetSiteNamesAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<string, GalleryUpdateSupport>> GetGalleryUpdateSupport(
        CancellationToken cancellationToken = default)
    {
        if (!_initialized)
        {
            return new Dictionary<string, GalleryUpdateSupport>();
        }

        var supportByName = await _backendConnector.GetGalleryUpdateSupportAsync(cancellationToken);
        return new Dictionary<string, GalleryUpdateSupport>(supportByName, StringComparer.OrdinalIgnoreCase);
    }

    public async Task<IReadOnlyDictionary<string, SiteSettingsSchema>> GetSiteSettingsSchemas(
        CancellationToken cancellationToken = default)
    {
        if (!_initialized)
        {
            return new Dictionary<string, SiteSettingsSchema>();
        }

        var schemaByName = await _backendConnector.GetSiteSettingsSchemasAsync(cancellationToken);
        return new Dictionary<string, SiteSettingsSchema>(schemaByName, StringComparer.OrdinalIgnoreCase);
    }

    public IReadOnlyDictionary<string, ISiteLoginHandler> GetSiteLoginHandlers() =>
        new Dictionary<string, ISiteLoginHandler>();

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (_initialized)
        {
            return;
        }

        _loading = true;

        try
        {
            _config = await _backendConnector.GetConfigAsync(cancellationToken);
            _initialized = true;
        }
        finally
        {
            _loading = false;
        }
    }

    private void Set<T>(T current, T value, Action<T> apply, Func<T, Config> createPatch)
    {
        if (EqualityComparer<T>.Default.Equals(current, value))
        {
            return;
        }

        apply(value);
        UpdateRemoteConfig(createPatch(value));
    }

    private void UpdateRemoteConfig(Config configPatch)
    {
        if (!_initialized || _loading)
        {
            return;
        }

        _ = UpdateRemoteConfigAsync(configPatch);
    }

    private async Task UpdateRemoteConfigAsync(Config configPatch, CancellationToken cancellationToken = default)
    {
        try
        {
            await _backendConnector.UpdateConfigAsync(configPatch, cancellationToken);
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
        }
    }
}
