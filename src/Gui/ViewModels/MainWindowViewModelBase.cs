using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Reactive;
using System.Reactive.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls.Notifications;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;
using NicheImageRipper.Core.DataStructures;
using NicheImageRipper.Core.Enums;
using NicheImageRipper.Core.History;
using NicheImageRipper.Core.Utility;
using NicheImageRipper.Gui.ExtensionMethods;
using NicheImageRipper.Gui.Services;
using NicheImageRipper.Gui.Services.Shared;
using NicheImageRipper.Sdk.Configuration;
using NicheImageRipper.Sdk.Enums;
using ReactiveUI;

namespace NicheImageRipper.Gui.ViewModels;

public abstract class MainWindowViewModelBase : ViewModelBase
{
    public IRipperClient RipperClient { get; }
    public IRipperSettings RipperSettings { get; }
    public IGuiSettings GuiSettings { get; }
    public ILogTextSource LogTextSource { get; }

    protected ILogger<MainWindowViewModelBase> Logger { get; }

    public abstract string Title { get; }
    public abstract bool IsThinClient { get; }

    private bool RipInProgress { get; set; }

    public string UrlInput
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = "";

    public int QueueCount
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasQueuedUrls));
        }
    }

    public bool HasQueuedUrls => QueueCount > 0;

    /// <summary>The URL being ripped that started first, or null when idle.</summary>
    public string? CurrentUrl
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasCurrentUrl));
        }
    }

    public bool HasCurrentUrl => CurrentUrl is not null;

    /// <summary>Every URL being ripped, in the order they started.</summary>
    public ObservableCollection<ActiveRipViewModel> ActiveRips { get; } = [];

    public string ActiveRipsHeader
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "Now ripping";

    public bool HasSelectedUrls
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public IReadOnlyList<string> ThemeOptions => ThemeManager.Themes;

    public string SelectedTheme
    {
        get;
        set
        {
            value ??= ThemeManager.System; // ListBox briefly clears its selection while re-templating
            SetSetting(ref field, value, v => GuiSettings.Theme = v);
            ThemeManager.ApplyTheme(value);
        }
    } = ThemeManager.System;

    public IReadOnlyList<AccentOption> AccentOptions => AccentOption.All;

    public AccentOption SelectedAccent
    {
        get;
        set
        {
            value ??= AccentOption.All[0];
            SetSetting(ref field, value, v => GuiSettings.AccentColor = v.Hex ?? "");
            ThemeManager.ApplyAccent(value.Hex);
        }
    } = AccentOption.All[0];

    public double ProgressPercent
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsProgressIndeterminate
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string ProgressText
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "";

    /// <summary>The strip keeps its space when idle so the layout doesn't jump when a rip starts.</summary>
    public double ProgressStripOpacity
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string CoreVersionText
    {
        get;
        protected set => this.RaiseAndSetIfChanged(ref field, value);
    } = "";

    public bool ShowLogTimestampAndLevel
    {
        get;
        set
        {
            SetSetting(ref field, value, v => GuiSettings.ShowLogTimestampAndLevel = v);
            LogTextSource.ShowTimestampAndLevel = value;
        }
    }

    public bool ShowDebugLogs
    {
        get;
        set
        {
            SetSetting(ref field, value, v => GuiSettings.ShowDebugLogs = v);
            LogTextSource.ShowDebug = value;
        }
    }

    public bool WrapLogLines
    {
        get;
        set => SetSetting(ref field, value, v => GuiSettings.WrapLogLines = v);
    }

    /// <summary>"All workers", then one entry per rip worker up to the Concurrent rips setting.</summary>
    public ObservableCollection<LogWorkerOption> LogWorkerOptions { get; } = [LogWorkerOption.All];

    /// <summary>Which worker's logs the Logs tab shows; <see cref="LogWorkerOption.All"/> shows everything.</summary>
    public LogWorkerOption SelectedLogWorker
    {
        get;
        set
        {
            // The ComboBox briefly clears its selection while its items are rebuilt
            value ??= LogWorkerOption.All;
            this.RaiseAndSetIfChanged(ref field, value);
            LogTextSource.WorkerFilter = value.Worker;
        }
    } = LogWorkerOption.All;

    /// <summary>
    ///     Offers a worker for each concurrent rip the setting allows, plus any worker still in the log from a higher
    ///     setting, keeping the selection if it's still offered. Each worker is labelled with the site it's ripping.
    /// </summary>
    private void RefreshLogWorkerOptions()
    {
        var workerCount = Math.Max(RipperSettings.MaxConcurrentRips,
            ActiveRips.Count == 0 ? 0 : ActiveRips.Max(r => r.Worker));
        workerCount = Math.Max(workerCount, SelectedLogWorker.Worker ?? 0);
        var wanted = Enumerable.Range(0, workerCount + 1).Select(w => w == 0 ? (int?)null : w);
        if (!LogWorkerOptions.Select(o => o.Worker).SequenceEqual(wanted))
        {
            // Keep the existing entries (and the selection) for workers still offered
            var existing = LogWorkerOptions.ToDictionary(o => o.Worker ?? 0);
            var selected = SelectedLogWorker;
            LogWorkerOptions.Clear();
            LogWorkerOptions.Add(LogWorkerOption.All);
            for (var worker = 1; worker <= workerCount; worker++)
            {
                LogWorkerOptions.Add(existing.GetValueOrDefault(worker) ?? LogWorkerOption.ForWorker(worker));
            }

            SelectedLogWorker = selected;
        }

        foreach (var option in LogWorkerOptions.Where(o => o.Worker is not null))
        {
            var rip = ActiveRips.FirstOrDefault(r => r.Worker == option.Worker);
            option.Site = rip is null ? null : UrlUtility.ExtractSiteName(rip.Url) ?? rip.Url;
        }
    }

    private LogWorkerOption FindLogWorkerOption(int worker) =>
        LogWorkerOptions.FirstOrDefault(o => o.Worker == worker) ?? LogWorkerOption.ForWorker(worker);

    /// <summary>Index of the main window's tab being shown (Queue, History, Logs, Settings).</summary>
    public int SelectedMainTabIndex
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    private const int LogsTabIndex = 2;

    /// <summary>Switches to the Logs tab, filtered to <paramref name="worker"/>'s lines.</summary>
    public void ShowLogsOfWorker(int worker)
    {
        RefreshLogWorkerOptions();
        SelectedLogWorker = FindLogWorkerOption(worker);
        SelectedMainTabIndex = LogsTabIndex;
    }

    public int CurrentHistoryPage
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            CurrentHistoryPageDisplay = value.ToString();
        }
    } = 1;

    /// <summary>Text of the page number box; applied by <see cref="GoToEnteredHistoryPage"/>.</summary>
    public string CurrentHistoryPageDisplay
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = "1";

    public bool CanGoToPreviousHistoryPage
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool CanGoToNextHistoryPage
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string HistoryFilterText
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = "";

    public FilenameScheme[] FilenameSchemes { get; } = Enum.GetValues<FilenameScheme>();
    public UnzipProtocol[] UnzipProtocols { get; } = Enum.GetValues<UnzipProtocol>();

    public FilenameScheme FilenameScheme
    {
        get;
        set => SetSetting(ref field, value, v => RipperSettings.FilenameScheme = v);
    }

    public UnzipProtocol UnzipProtocol
    {
        get;
        set => SetSetting(ref field, value, v => RipperSettings.UnzipProtocol = v);
    }

    public string MaxRetriesDisplay
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string MaxConcurrentRipsDisplay
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string RetryDelayDisplay
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string MaxBackoffDisplay
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ulong ProgressCurrent
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ulong ProgressTotal
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool ProgressHasError
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool ProgressIsPaused
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsRipping
    {
        get;
        protected set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int PageSize
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = 100;

    public double NameWidth
    {
        get;
        set
        {
            GuiSettings.NameWidth = value;
            this.RaiseAndSetIfChanged(ref field, value);
        }
    }

    public double UrlWidth
    {
        get;
        set
        {
            GuiSettings.UrlWidth = value;
            this.RaiseAndSetIfChanged(ref field, value);
        }
    }

    public double DateWidth
    {
        get;
        set
        {
            GuiSettings.DateWidth = value;
            this.RaiseAndSetIfChanged(ref field, value);
        }
    }

    public double CountWidth
    {
        get;
        set
        {
            GuiSettings.CountWidth = value;
            this.RaiseAndSetIfChanged(ref field, value);
        }
    }

    public string SavePath
    {
        get;
        set => SetSetting(ref field, value, v => RipperSettings.SavePath = v);
    } = "";

    public string UserAgent
    {
        get;
        set => SetSetting(ref field, value, v => RipperSettings.UserAgent = v);
    } = "";

    public bool SkipFailedDownloads
    {
        get;
        set => SetSetting(ref field, value, v => RipperSettings.SkipFailedDownloads = v);
    }

    public bool SaveUnfinishedUrls
    {
        get;
        set => SetSetting(ref field, value, v => RipperSettings.SaveUnfinishedUrls = v);
    }

    public ReRipBehavior[] ReRipBehaviors { get; } = Enum.GetValues<ReRipBehavior>();

    public ReRipBehavior ReRipBehavior
    {
        get;
        set => SetSetting(ref field, value, v => RipperSettings.ReRipBehavior = v);
    }

    public QueueCompletionAction[] QueueCompletionActions { get; } = Enum.GetValues<QueueCompletionAction>();

    public QueueCompletionAction QueueCompletionAction
    {
        get;
        set => SetSetting(ref field, value, v => RipperSettings.QueueCompletionAction = v);
    }

    public GalleryUpdateMode[] GalleryUpdateModes { get; } = Enum.GetValues<GalleryUpdateMode>();

    public GalleryUpdateMode GalleryUpdateMode
    {
        get;
        set => SetSetting(ref field, value, v => RipperSettings.GalleryUpdateMode = v);
    }

    public SubParserOverrideMode[] SubParserOverrideModes { get; } = Enum.GetValues<SubParserOverrideMode>();

    public SubParserOverrideMode SubParserOverrides
    {
        get;
        set => SetSetting(ref field, value, v => RipperSettings.SubParserOverrides = v);
    }

    public bool RemoveDuplicates
    {
        get;
        set => SetSetting(ref field, value, v => RipperSettings.RemoveDuplicates = v);
    }

    public bool RunPostProcessScript
    {
        get;
        set => SetSetting(ref field, value, v => RipperSettings.RunPostProcessScript = v);
    }

    public string FlareSolverrUri
    {
        get;
        set => SetSetting(ref field, value, v => RipperSettings.FlareSolverrUri = v);
    } = "";

    public bool CloseFlareSolverrSession
    {
        get;
        set => SetSetting(ref field, value, v => RipperSettings.CloseFlareSolverrSession = v);
    }

    public string CSWebDriverUri
    {
        get;
        set => SetSetting(ref field, value, v => RipperSettings.CSWebDriverUri = v);
    } = "";

    public FfmpegSource[] FfmpegSources { get; } = Enum.GetValues<FfmpegSource>();

    public FfmpegSource FfmpegSource
    {
        get;
        set
        {
            SetSetting(ref field, value, v => RipperSettings.FfmpegSource = v);
            this.RaisePropertyChanged(nameof(IsFfmpegPathEditable));
        }
    }

    public string FfmpegPath
    {
        get;
        set => SetSetting(ref field, value, v => RipperSettings.FfmpegPath = v);
    } = "";

    /// <summary>The path only matters for the System source.</summary>
    public bool IsFfmpegPathEditable => FfmpegSource == FfmpegSource.System;

    public int SiteConfigCount
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int SkipRuleCount
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    /// <summary>Thin client: connected to the backend. Always false in full mode.</summary>
    public bool Active
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(CanRip));
            this.RaisePropertyChanged(nameof(ConnectionText));
        }
    }

    public bool CanRip => !IsThinClient || Active;
    public string ConnectionText => Active ? "Connected" : "Disconnected";

    public ObservableCollection<string> UrlQueue { get; }
    public ObservableCollection<HistoryEntry> History { get; }

    /// <summary>Kept in sync by the queue ListBox (bound to its SelectedItems).</summary>
    public ObservableCollection<string> SelectedUrls { get; } = [];

    public string ConnectButtonDisplay
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = "Connect";

    public ReactiveCommand<CancellationToken, Unit> RipCommand { get; }
    public ReactiveCommand<CancellationToken, Unit> ClearCacheCommand { get; }
    public ReactiveCommand<CancellationToken, Unit> DequeueUrlsCommand { get; }
    public ReactiveCommand<CancellationToken, Unit> ClearQueueCommand { get; }
    public ReactiveCommand<CancellationToken, Unit> SaveQueueAndClearCommand { get; }
    public ReactiveCommand<CancellationToken, Unit> LoadUnfinishedUrlsCommand { get; }
    public ReactiveCommand<CancellationToken, Unit> QueueFromEmptyFoldersCommand { get; }
    public ReactiveCommand<Unit, Unit> ClearLogCommand { get; }
    public ReactiveCommand<string, Unit> ReRipUrlCommand { get; }
    public ReactiveCommand<CancellationToken, Unit> ConnectCommand { get; }
    public ReactiveCommand<CancellationToken, Unit> SkipCurrentEntryCommand { get; }
    public ReactiveCommand<CancellationToken, Unit> SkipCurrentFileCommand { get; }
    public ReactiveCommand<CancellationToken, Unit> ViewCurrentRipFilesCommand { get; }
    public ReactiveCommand<CancellationToken, Unit> EditSiteConfigsCommand { get; }
    public ReactiveCommand<Unit, Unit> EditSkipRulesCommand { get; }
    public ReactiveCommand<CancellationToken, Unit> CheckForUpdatesCommand { get; }
    public Interaction<ConfirmationViewModel, ConfirmationViewModel?> ShowConfirmationDialog { get; } = new();
    public Interaction<SiteConfigEditorViewModel, bool> ShowSiteConfigDialog { get; } = new();
    public Interaction<SkipRulesEditorViewModel, bool> ShowSkipRulesDialog { get; } = new();
    /// <summary>Returns the full path of the URL list to load, or null if cancelled.</summary>
    public Interaction<UnfinishedUrlsViewModel, string?> ShowUnfinishedUrlsDialog { get; } = new();
    public Interaction<CurrentRipFilesViewModel, Unit> ShowCurrentRipFilesDialog { get; } = new();

    /// <summary>Closes the main window, which saves before exiting.</summary>
    public Interaction<Unit, Unit> CloseWindow { get; } = new();

    public event Action<int, int>? ProgressChanged;
    public event Action? ProgressErrored;
    public event Action<string, string, NotificationType, long>? OnNotification;

    protected MainWindowViewModelBase(IRipperClient ripperClient, IRipperSettings ripperSettings,
                                      IGuiSettings guiSettings, ILogTextSource logTextSource,
                                      ILogger<MainWindowViewModelBase> logger)
    {
        Logger = logger;
        RipperClient = ripperClient;

        RipperSettings = ripperSettings;
        MaxRetriesDisplay = "";
        MaxConcurrentRipsDisplay = "";
        RetryDelayDisplay = "";
        MaxBackoffDisplay = "";
        RefreshSettings();

        GuiSettings = guiSettings;
        NameWidth = GuiSettings.NameWidth;
        UrlWidth = GuiSettings.UrlWidth;
        DateWidth = GuiSettings.DateWidth;
        CountWidth = GuiSettings.CountWidth;

        LogTextSource = logTextSource;
        SelectedTheme = ThemeManager.Themes.FirstOrDefault(t => string.Equals(t, GuiSettings.Theme,
            StringComparison.OrdinalIgnoreCase)) ?? ThemeManager.System;
        SelectedAccent = AccentOption.All.FirstOrDefault(a => string.Equals(a.Hex ?? "", GuiSettings.AccentColor,
            StringComparison.OrdinalIgnoreCase)) ?? AccentOption.All[0];
        ShowLogTimestampAndLevel = GuiSettings.ShowLogTimestampAndLevel;
        ShowDebugLogs = GuiSettings.ShowDebugLogs;
        WrapLogLines = GuiSettings.WrapLogLines;
        RefreshLogWorkerOptions();

        RipCommand = ReactiveCommand.CreateFromTask<CancellationToken>(QueueAndRip);
        ClearCacheCommand = ReactiveCommand.CreateFromTask<CancellationToken>(ClearCache);
        SelectedUrls.CollectionChanged += (_, _) => HasSelectedUrls = SelectedUrls.Count > 0;
        DequeueUrlsCommand = ReactiveCommand.CreateFromTask<CancellationToken>(DequeueUrls,
            this.WhenAnyValue(x => x.HasSelectedUrls));
        ClearQueueCommand = ReactiveCommand.CreateFromTask<CancellationToken>(ClearQueue,
            this.WhenAnyValue(x => x.QueueCount, count => count > 0));
        SaveQueueAndClearCommand = ReactiveCommand.CreateFromTask<CancellationToken>(SaveQueueAndClear,
            this.WhenAnyValue(x => x.QueueCount, count => count > 0));
        ClearLogCommand = ReactiveCommand.Create(() => LogTextSource.Clear());
        LoadUnfinishedUrlsCommand = ReactiveCommand.CreateFromTask<CancellationToken>(LoadUnfinishedUrls);
        QueueFromEmptyFoldersCommand = ReactiveCommand.CreateFromTask<CancellationToken>(QueueFromEmptyFolders);
        ReRipUrlCommand = ReactiveCommand.CreateFromTask<string>(Rerip);
        ConnectCommand = ReactiveCommand.CreateFromTask<CancellationToken>(ToggleStateToRemote);
        SkipCurrentEntryCommand = ReactiveCommand.CreateFromTask<CancellationToken>(RipperClient.SkipCurrentEntry);
        SkipCurrentFileCommand = ReactiveCommand.CreateFromTask<CancellationToken>(ct => SkipCurrentFile(null, ct));
        ViewCurrentRipFilesCommand =
            ReactiveCommand.CreateFromTask<CancellationToken>(ct => ViewCurrentRipFiles(null, ct));
        EditSiteConfigsCommand = ReactiveCommand.CreateFromTask<CancellationToken>(EditSiteConfigs);
        EditSkipRulesCommand = ReactiveCommand.CreateFromTask(EditSkipRules);
        CheckForUpdatesCommand = ReactiveCommand.CreateFromTask<CancellationToken>(CheckForUpdates);
        UrlQueue = new ObservableCollection<string>([]);
        History = new ObservableCollection<HistoryEntry>([]);

        RipperClient.OnUrlQueueUpdated += OnUrlQueueUpdated;
        // Overall progress is summed from each rip's, so it always matches the cards
        RipperClient.OnRipProgressChanged += OnRipProgressChanged;
        RipperClient.OnRipStopped += OnRipStopped;
        RipperClient.OnHistoryUpdated += OnHistoryUpdated;
        RipperClient.OnQueueCompleted += () => Dispatcher.UIThread.Post(async void () =>
        {
            try
            {
                await OnQueueCompleted();
            }
            catch (Exception e)
            {
                Logger.LogError(e, "Failed to carry out the queue completion action");
            }
        });
    }

    private bool _initialized;

    protected virtual async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (_initialized)
        {
            return;
        }

        _initialized = true;
        await RipperClient.InitializeAsync(cancellationToken);
        await RipperSettings.InitializeAsync(cancellationToken);
        await GuiSettings.InitializeAsync(cancellationToken);
        // Thin settings are only known once fetched from the backend, so re-sync what the settings tab shows
        Dispatcher.UIThread.Post(RefreshSettings);
        var coreVersion = await RipperClient.GetCoreVersion(cancellationToken);
        Dispatcher.UIThread.Post(() => CoreVersionText = $"Core v{coreVersion}");
        OnUrlQueueUpdated();
        await RefreshHistory(cancellationToken);
    }

    /// <summary>
    ///     Called once the main window has opened. Full mode initializes immediately; the thin client overrides this
    ///     because it can only initialize after connecting to the backend.
    /// </summary>
    public virtual Task StartAsync(CancellationToken cancellationToken = default)
    {
        return InitializeAsync(cancellationToken);
    }

    /// <summary>
    ///     Re-reads every setting from <see cref="RipperSettings"/> so the settings tab matches the current config.
    /// </summary>
    public void RefreshSettings()
    {
        _refreshingSettings = true;
        try
        {
            UserAgent = RipperSettings.UserAgent;
            SavePath = RipperSettings.SavePath;
            FilenameScheme = RipperSettings.FilenameScheme;
            UnzipProtocol = RipperSettings.UnzipProtocol;
            RemoveDuplicates = RipperSettings.RemoveDuplicates;
            RunPostProcessScript = RipperSettings.RunPostProcessScript;
            SkipFailedDownloads = RipperSettings.SkipFailedDownloads;
            SaveUnfinishedUrls = RipperSettings.SaveUnfinishedUrls;
            ReRipBehavior = RipperSettings.ReRipBehavior;
            QueueCompletionAction = RipperSettings.QueueCompletionAction;
            GalleryUpdateMode = RipperSettings.GalleryUpdateMode;
            SubParserOverrides = RipperSettings.SubParserOverrides;
            MaxRetriesDisplay = RipperSettings.MaxRetries.ToString();
            MaxConcurrentRipsDisplay = RipperSettings.MaxConcurrentRips.ToString();
            // Null while the constructor's first refresh runs; the constructor offers the workers itself
            if (LogTextSource is not null)
            {
                RefreshLogWorkerOptions();
            }

            RetryDelayDisplay = RipperSettings.RetryDelay.ToString();
            MaxBackoffDisplay = RipperSettings.MaxBackoffSeconds.ToString();
            FlareSolverrUri = RipperSettings.FlareSolverrUri;
            CloseFlareSolverrSession = RipperSettings.CloseFlareSolverrSession;
            CSWebDriverUri = RipperSettings.CSWebDriverUri;
            FfmpegSource = RipperSettings.FfmpegSource;
            FfmpegPath = RipperSettings.FfmpegPath;
            SiteConfigCount = RipperSettings.Sites.Count;
            SkipRuleCount = RipperSettings.SkipRules.Count;
        }
        finally
        {
            _refreshingSettings = false;
        }
    }

    private bool _refreshingSettings;

    /// <summary>
    ///     Sets a settings-tab property and pushes the new value to <see cref="RipperSettings"/>, unless the change
    ///     came from <see cref="RefreshSettings"/> (which is reading those values, not changing them).
    /// </summary>
    private void SetSetting<T>(ref T field, T value, Action<T> apply,
                               [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }

        this.RaiseAndSetIfChanged(ref field, value, propertyName);
        if (!_refreshingSettings)
        {
            apply(value);
        }
    }

    private async Task EditSiteConfigs(CancellationToken cancellationToken = default)
    {
        if (IsThinClient && !Active)
        {
            Notify("Connect to the backend before editing site configs", "Site Configs", NotificationType.Warning);
            return;
        }

        var knownSiteNames = await RipperSettings.GetKnownSiteNames(cancellationToken);
        var updateSupport = await RipperSettings.GetGalleryUpdateSupport(cancellationToken);
        var settingsSchemas = await RipperSettings.GetSiteSettingsSchemas(cancellationToken);
        var editor = new SiteConfigEditorViewModel(RipperSettings.Sites, knownSiteNames, updateSupport, settingsSchemas,
            RipperSettings.GetSiteLoginHandlers());
        var saved = await ShowSiteConfigDialog.Handle(editor);
        if (!saved)
        {
            return;
        }

        RipperSettings.SetSites(editor.BuildSiteConfigs());
        SiteConfigCount = RipperSettings.Sites.Count;
        Notify("Site configs updated", "Site Configs", NotificationType.Success);
    }

    private async Task EditSkipRules()
    {
        if (IsThinClient && !Active)
        {
            Notify("Connect to the backend before editing skip rules", "Skip Rules", NotificationType.Warning);
            return;
        }

        var editor = new SkipRulesEditorViewModel(RipperSettings.SkipRules);
        var saved = await ShowSkipRulesDialog.Handle(editor);
        if (!saved)
        {
            return;
        }

        RipperSettings.SetSkipRules(editor.BuildSkipRules());
        SkipRuleCount = RipperSettings.SkipRules.Count;
        Notify("Skip rules updated", "Skip Rules", NotificationType.Success);
    }

    private async Task CheckForUpdates(CancellationToken cancellationToken = default)
    {
        try
        {
            var result = await RipperClient.CheckForUpdate(cancellationToken);
            switch (result.IsLatest)
            {
                case null:
                    Notify("Couldn't retrieve the latest version from GitHub", "Check For Updates",
                        NotificationType.Warning);
                    break;
                case true:
                    Notify($"You're on the latest version (v{result.CurrentVersion})", "Check For Updates",
                        NotificationType.Success);
                    break;
                case false:
                    Logger.LogInformation("Update available: {LatestVersion} (current {CurrentVersion})",
                        result.LatestVersion, result.CurrentVersion);
                    Notify($"Update available: v{result.LatestVersion} (current v{result.CurrentVersion})",
                        "Check For Updates", NotificationType.Information, ISnackbar.ActionableExpirationMs);
                    break;
            }
        }
        catch (Exception e)
        {
            Logger.LogError(e, "Failed to check for updates");
            Notify("Failed to check for updates", "Check For Updates", NotificationType.Error);
        }
    }

    /// <summary>Clears what the window shows about a backend's queue, e.g. after disconnecting from it.</summary>
    protected void ClearRemoteQueueDisplay()
    {
        Dispatcher.UIThread.Post(() =>
        {
            UrlQueue.Clear();
            QueueCount = 0;
            SyncActiveRips([]);
        });
    }

    private Task ToggleStateToRemote(CancellationToken cancellationToken = default)
    {
        return Active ? DisconnectFromRemote(cancellationToken) : ConnectToRemote(cancellationToken);
    }

    protected virtual Task ConnectToRemote(CancellationToken cancellationToken = default)
    {
        return Task.CompletedTask;
    }

    protected virtual Task DisconnectFromRemote(CancellationToken cancellationToken = default)
    {
        return Task.CompletedTask;
    }

    private Task ClearCache(CancellationToken cancellationToken = default)
    {
        return RipperClient.ClearCache(cancellationToken);
    }

    private Task DequeueUrls(CancellationToken cancellationToken = default)
    {
        // Copy: the ListBox edits SelectedUrls as the removed items disappear from the queue
        return RipperClient.DequeueUrls(SelectedUrls.ToList(), cancellationToken);
    }

    private async Task ClearQueue(CancellationToken cancellationToken = default)
    {
        var urls = UrlQueue.ToList();
        if (urls.Count == 0)
        {
            return;
        }

        var message = $"Remove all {urls.Count} URL(s) from the queue?";
        if (ActiveRips.Count == 1)
        {
            message += "\nThe URL currently being ripped will finish, but won't be retried.";
        }
        else if (ActiveRips.Count > 1)
        {
            message += $"\nThe {ActiveRips.Count} URLs currently being ripped will finish, but won't be retried.";
        }

        var confirmation = await ShowConfirmationDialog.Handle(new ConfirmationViewModel { Message = message });
        if (confirmation?.Confirmed != true)
        {
            return;
        }

        await RipperClient.DequeueUrls(urls, cancellationToken);
    }

    private async Task SaveQueueAndClear(CancellationToken cancellationToken = default)
    {
        var count = UrlQueue.Count;
        if (count == 0)
        {
            return;
        }

        var message = $"Save {count} URL(s) to a file and clear the queue?\n" +
                      "Use Load unfinished… to pick them up again later.";
        if (ActiveRips.Count == 1)
        {
            message += "\nThe URL currently being ripped will finish, and is included in the file in case it doesn't.";
        }
        else if (ActiveRips.Count > 1)
        {
            message += $"\nThe {ActiveRips.Count} URLs currently being ripped will finish, and are included in the " +
                       "file in case they don't.";
        }

        var confirmation = await ShowConfirmationDialog.Handle(new ConfirmationViewModel { Message = message });
        if (confirmation?.Confirmed != true)
        {
            return;
        }

        try
        {
            var path = await RipperClient.SaveQueueToFileAndClear(cancellationToken);
            if (path is not null)
            {
                Notify($"Saved {count} URL(s) to {Path.GetFileName(path)}", "Save and clear queue",
                    NotificationType.Success);
            }
        }
        catch (Exception e)
        {
            Logger.LogError(e, "Failed to save and clear the queue");
            Notify("Couldn't save the queue; it hasn't been cleared", "Save and clear queue", NotificationType.Error);
        }
    }

    private async Task QueueFromEmptyFolders(CancellationToken cancellationToken = default)
    {
        const string title = "Queue empty folders";
        try
        {
            var queued = await RipperClient.QueueUrlsFromEmptyDirectories(cancellationToken);
            if (queued.Count == 0)
            {
                Notify("No empty rip folders to queue", title);
                return;
            }

            Notify($"Queued {queued.Count} URL(s) from empty folders", title, NotificationType.Success);
        }
        catch (Exception e)
        {
            Logger.LogError(e, "Failed to queue URLs from empty folders");
            Notify("Couldn't queue URLs from empty folders", title, NotificationType.Error);
        }
    }

    private async Task QueueAndRip(CancellationToken cancellationToken = default)
    {
        var input = UrlInput;
        if (string.IsNullOrWhiteSpace(input) && await RipperClient.GetUrlQueueCount(cancellationToken) == 0)
        {
            return;
        }

        Logger.LogDebug("Queuing URL: {url}", input);

        UrlInput = "";
        _ = Task.Run(() => QueueUrls(input, cancellationToken), cancellationToken);
    }

    private async Task QueueUrls(string input, CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrWhiteSpace(input))
        {
            // Shorthands such as "booru tag1 tag2" are expanded by Core (so the thin client's backend does it too)
            var rejectedUrls = await RipperClient.QueueUrls(input, cancellationToken);

            if (rejectedUrls.Count != 0)
            {
                var urlsToRequeue = new List<RejectedUrlInfo>(rejectedUrls.Count);
                foreach (var failedUrl in rejectedUrls.Urls)
                {
                    switch (failedUrl.Reason)
                    {
                        case QueueFailureReason.None:
                            break;
                        case QueueFailureReason.AlreadyQueued:
                            Logger.LogInformation("URL already queued: {Url}", failedUrl.Url);
                            Notify($"URL already queued: {failedUrl.Url}", "Queue URL", NotificationType.Warning);
                            break;
                        case QueueFailureReason.NotSupported:
                            Logger.LogWarning("URL not supported: {Url}", failedUrl.Url);
                            Notify($"URL not supported: {failedUrl.Url}", "Queue URL", NotificationType.Error);
                            break;
                        case QueueFailureReason.PreviouslyProcessed:
                            var response = ReRipBehavior switch
                            {
                                ReRipBehavior.Always => true,
                                ReRipBehavior.Never => false,
                                _ => await ConfirmReripUrl(failedUrl.Url, cancellationToken),
                            };
                            if (ReRipBehavior == ReRipBehavior.Never)
                            {
                                Notify($"Already ripped, skipping: {failedUrl.Url}", "Queue URL");
                            }

                            if (response)
                            {
                                Logger.LogDebug("Re-ripping URL: {Url}", failedUrl.Url);
                                urlsToRequeue.Add(failedUrl);
                            }
                            else
                            {
                                Logger.LogDebug("Skipping re-rip for URL: {Url}", failedUrl.Url);
                            }

                            break;
                        default:
                            throw new InvalidOperationException("Invalid QueueFailureReason: " + failedUrl.Reason);
                    }
                }

                await RipperClient.RequeueUrls(rejectedUrls.WithRejectedUrls(urlsToRequeue), cancellationToken);
            }
        }

        Logger.LogDebug("URLS in queue: {count}", await RipperClient.GetUrlQueueCount(cancellationToken));

        if (RipInProgress)
        {
            return;
        }

        await Task.Run(() => Rip(cancellationToken), cancellationToken);
    }

    private async Task<bool> ConfirmReripUrl(string url, CancellationToken cancellationToken = default)
    {
        var confirmationViewModel = new ConfirmationViewModel
        {
            Message = $"Are you sure you want to re-rip this URL?\n{url}"
        };

        var result = await Dispatcher.UIThread.InvokeAsync(async () =>
        {
            var temp = await ShowConfirmationDialog.Handle(confirmationViewModel);
            return temp;
        });
        return result?.Confirmed ?? false;
    }

    private async Task Rerip(string url, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            Logger.LogWarning("Cannot re-rip an empty URL.");
            return;
        }

        Logger.LogDebug("Re-ripping URL: {url}", url);
        await RipperClient.ForceQueueUrl(url, cancellationToken);

        Logger.LogDebug("URLS in queue: {count}", await RipperClient.GetUrlQueueCount(cancellationToken));

        if (RipInProgress)
        {
            return;
        }

        await Task.Run(() => Rip(cancellationToken), cancellationToken);
    }

    private async Task Rip(CancellationToken cancellationToken = default)
    {
        RipInProgress = true;
        try
        {
            await RipperClient.Rip(cancellationToken);
            ClearProgressState();
        }
        catch (Exception e)
        {
            Dispatcher.UIThread.Post(() =>
            {
                Logger.LogError(e, "Error occurred while ripping");
                SetProgressError();
            });
        }
        finally
        {
            RipInProgress = false;
        }
    }

    /// <summary>Reloads the history page being shown, so rips that workers finish appear without paging.</summary>
    private void OnHistoryUpdated()
    {
        Dispatcher.UIThread.Post(async void () =>
        {
            try
            {
                await RefreshHistory();
            }
            catch (Exception e)
            {
                Logger.LogError(e, "Error occurred while refreshing history");
            }
        });
    }

    protected void OnUrlQueueUpdated()
    {
        Dispatcher.UIThread.Post(async void () =>
        {
            try
            {
                var queue = (await RipperClient.GetUrlQueue()).ToList();
                var activeRips = await RipperClient.GetActiveRips();
                // Sync in place so the user's selection and scroll position survive queue changes mid-rip
                UrlQueue.SyncTo(queue);
                QueueCount = queue.Count;
                SyncActiveRips(activeRips);
            }
            catch (Exception e)
            {
                Logger.LogError(e, "Error occurred while fetching url queue");
            }
        });
    }

    /// <summary>
    ///     Makes <see cref="ActiveRips"/> match <paramref name="rips"/>: cards of finished rips go, new ones are added,
    ///     and the rest keep their place and take the latest progress.
    /// </summary>
    private void SyncActiveRips(IReadOnlyList<ActiveRipInfo> rips)
    {
        var urls = rips.Select(r => r.Url).ToHashSet();
        for (var i = ActiveRips.Count - 1; i >= 0; i--)
        {
            if (!urls.Contains(ActiveRips[i].Url))
            {
                ActiveRips.RemoveAt(i);
            }
        }

        foreach (var rip in rips)
        {
            var card = FindActiveRip(rip.Url) ?? AddActiveRip(rip.Url);
            card.Worker = rip.Worker;
            card.SetProgress(rip.Current, rip.Total);
            card.SetFailed(rip.Failed, rip.Error);
        }

        CurrentUrl = ActiveRips.Count == 0 ? null : ActiveRips[0].Url;
        ActiveRipsHeader = ActiveRips.Count > 1 ? $"Now ripping ({ActiveRips.Count})" : "Now ripping";
        RefreshLogWorkerOptions();
        OnOverallProgressChanged();
    }

    private ActiveRipViewModel? FindActiveRip(string url) => ActiveRips.FirstOrDefault(r => r.Url == url);

    private ActiveRipViewModel AddActiveRip(string url)
    {
        var card = new ActiveRipViewModel(url, SkipCurrentFile, ViewCurrentRipFiles, ShowLogsOfWorker, RestartRip,
            CleanStartRip);
        ActiveRips.Add(card);
        return card;
    }

    private void OnRipProgressChanged(string url, int current, int total)
    {
        Dispatcher.UIThread.Post(() =>
        {
            // A rip's first progress can arrive before the queue update that lists it
            var card = FindActiveRip(url);
            if (card is null)
            {
                card = AddActiveRip(url);
                CurrentUrl ??= url;
                ActiveRipsHeader = ActiveRips.Count > 1 ? $"Now ripping ({ActiveRips.Count})" : "Now ripping";
            }

            card.SetProgress(current, total);
            OnOverallProgressChanged();
        });
    }

    /// <summary>Sums every rip into the overall progress shown in the strip, status bar and taskbar.</summary>
    private void OnOverallProgressChanged()
    {
        var current = ActiveRips.Sum(r => r.ProgressCurrent);
        var total = ActiveRips.Sum(r => r.ProgressTotal);
        ProgressCurrent = (ulong)current;
        ProgressTotal = (ulong)total;
        UpdateProgressDisplay();
        // Raised on the UI thread: the taskbar COM object is apartment-threaded and was created there
        ProgressChanged?.Invoke(current, total);
    }

    private void OnRipStopped(RipStopReason reason)
    {
        if (reason != RipStopReason.OutOfDiskSpace)
        {
            return;
        }

        SetProgressError();
        Notify("Ripping stopped: not enough disk space. The queue was kept; free up space, then select Rip to continue.",
            "Ripping stopped", NotificationType.Error, ISnackbar.BlockingErrorExpirationMs);
    }

    /// <summary>
    ///     Carries out <see cref="QueueCompletionAction"/> after a countdown the user can cancel or skip. Called on the
    ///     UI thread.
    /// </summary>
    private async Task OnQueueCompleted()
    {
        var action = QueueCompletionAction;
        if (action == QueueCompletionAction.Nothing)
        {
            return;
        }

        var description = SystemPower.Describe(action);
        var confirmation = await ShowConfirmationDialog.Handle(new ConfirmationViewModel
        {
            Message = $"All rips are done. NicheImageRipper will {description} in:",
            AcceptText = "Now",
            RejectText = "Cancel",
            AutoAcceptAfter = SystemPower.Countdown,
        });
        if (confirmation?.Confirmed != true)
        {
            Notify($"Cancelled: didn't {description}", "Queue finished");
            return;
        }

        // Ripping again during the countdown means the user wants to stay
        if (RipInProgress)
        {
            return;
        }

        if (action == QueueCompletionAction.Close)
        {
            await CloseWindow.Handle(Unit.Default);
            return;
        }

        try
        {
            await SaveDataAsync();
            SystemPower.Perform(action);
        }
        catch (Exception e)
        {
            Logger.LogError(e, "Couldn't {Action}", description);
            Notify($"Couldn't {description}: {e.Message}", "Queue finished", NotificationType.Error);
        }
    }

    private void UpdateProgressDisplay()
    {
        var ripping = CurrentUrl is not null;
        ProgressStripOpacity = ripping ? 1 : 0;
        // Before the first file is counted (e.g. while the page is being parsed) there's nothing to measure
        IsProgressIndeterminate = ripping && ProgressTotal == 0;
        ProgressPercent = ProgressTotal == 0 ? 0 : Math.Min(100, ProgressCurrent * 100.0 / ProgressTotal);
        ProgressText = !ripping ? "" : ProgressTotal == 0 ? "Preparing…" : $"{ProgressCurrent} of {ProgressTotal} files";
    }

    private async Task LoadUnfinishedUrls(CancellationToken cancellationToken = default)
    {
        // Snapshots live in the Core's working directory, which is this process's for the full GUI
        var directory = Path.GetFullPath(NicheImageRipper.Core.NicheImageRipper.UnfinishedUrlsDirectory);
        var files = await Task.Run(() => UnfinishedUrlsViewModel.ScanDirectory(directory), cancellationToken);
        var path = await ShowUnfinishedUrlsDialog.Handle(new UnfinishedUrlsViewModel(directory, files, IsThinClient));
        if (path is null)
        {
            return;
        }

        try
        {
            await RipperClient.LoadUrlFile(path, cancellationToken);
            Notify($"Loaded URLs from {Path.GetFileName(path)}", "Load unfinished URLs", NotificationType.Success);
        }
        catch (Exception e)
        {
            Logger.LogError(e, "Failed to load URL list {Path}", path);
            Notify($"Couldn't load {Path.GetFileName(path)}", "Load unfinished URLs", NotificationType.Error);
        }
    }

    /// <summary>Saves the queue, partial-rip state and config (in thin mode, asks the backend to), then GUI settings.</summary>
    public async Task SaveDataAsync()
    {
        try
        {
            await RipperClient.SaveData();
        }
        finally
        {
            GuiSettings.Save();
        }
    }

    public void Cleanup()
    {
        RipperClient.Dispose();
    }

    private HistoryFilter? _historyFilter;
    private int _historyLoadId;

    // The page last asked for, which a refresh reloads so it can't undo a navigation that's still loading
    private int _requestedHistoryPage = 1;

    private int GetHistoryPageCount(int historyCount) => Math.Max(1, (historyCount + PageSize - 1) / PageSize);

    public Task PreviousHistoryPage(CancellationToken cancellationToken = default)
    {
        return CanGoToPreviousHistoryPage ? GoToHistoryPage(CurrentHistoryPage - 1, cancellationToken) : Task.CompletedTask;
    }

    public Task NextHistoryPage(CancellationToken cancellationToken = default)
    {
        return CanGoToNextHistoryPage ? GoToHistoryPage(CurrentHistoryPage + 1, cancellationToken) : Task.CompletedTask;
    }

    /// <summary>Goes to the page typed into the page number box, or restores the box if it isn't a number.</summary>
    public Task GoToEnteredHistoryPage(CancellationToken cancellationToken = default)
    {
        if (!int.TryParse(CurrentHistoryPageDisplay.Trim(), out var page))
        {
            CurrentHistoryPageDisplay = CurrentHistoryPage.ToString();
            return Task.CompletedTask;
        }

        return GoToHistoryPage(page, cancellationToken);
    }

    /// <summary>Applies <see cref="HistoryFilterText"/> (empty clears the filter) and returns to the first page.</summary>
    public Task ApplyHistoryFilter(CancellationToken cancellationToken = default)
    {
        var input = HistoryFilterText.Trim();
        _historyFilter = string.IsNullOrEmpty(input) ? null : HistoryFilter.Parse(input);
        return GoToHistoryPage(1, cancellationToken);
    }

    public Task ClearHistoryFilter(CancellationToken cancellationToken = default)
    {
        HistoryFilterText = "";
        _historyFilter = null;
        return GoToHistoryPage(1, cancellationToken);
    }

    public Task RefreshHistory(CancellationToken cancellationToken = default)
    {
        return GoToHistoryPage(Volatile.Read(ref _requestedHistoryPage), cancellationToken);
    }

    /// <param name="page">One-based page number; clamped to the pages that exist.</param>
    private async Task GoToHistoryPage(int page, CancellationToken cancellationToken = default)
    {
        var loadId = Interlocked.Increment(ref _historyLoadId);
        Volatile.Write(ref _requestedHistoryPage, page);
        var filter = _historyFilter;

        // Off the UI thread: the first history call opens the database, which can take a moment
        var (historyCount, loadedPage, history) = await Task.Run(async () =>
        {
            var count = await RipperClient.GetHistoryCount(cancellationToken);
            // The count ignores the filter, so only clamp the upper bound when unfiltered
            var targetPage = filter is null ? Math.Clamp(page, 1, GetHistoryPageCount(count)) : Math.Max(page, 1);
            var entries = await RipperClient.GetHistoryPage(targetPage - 1, PageSize, filter, cancellationToken);
            return (count, targetPage, entries);
        }, cancellationToken);

        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            // A newer navigation started while this one was loading; let that one win
            if (loadId != Volatile.Read(ref _historyLoadId))
            {
                return;
            }

            CurrentHistoryPage = loadedPage;
            CurrentHistoryPageDisplay = loadedPage.ToString();
            CanGoToPreviousHistoryPage = loadedPage > 1;
            // With a filter the total is unknown, so assume another page exists while pages come back full
            CanGoToNextHistoryPage = filter is null
                ? loadedPage < GetHistoryPageCount(historyCount)
                : history.Count == PageSize;
            History.Update(history);
        });
        Logger.LogDebug("History page {Page} ({Count} entries, {Total} total)", loadedPage, history.Count, historyCount);
    }

    public void SetMaxRetries(int maxRetries)
    {
        // Core treats MaxRetries as the total number of attempts, so 0 would never rip anything
        if (maxRetries >= 1)
        {
            RipperSettings.MaxRetries = maxRetries;
        }

        MaxRetriesDisplay = RipperSettings.MaxRetries.ToString();
    }

    public void SetMaxConcurrentRips(int maxConcurrentRips)
    {
        if (maxConcurrentRips >= 1)
        {
            RipperSettings.MaxConcurrentRips = maxConcurrentRips;
        }

        MaxConcurrentRipsDisplay = RipperSettings.MaxConcurrentRips.ToString();
        RefreshLogWorkerOptions();
    }

    public void SetRetryDelay(int retryDelay)
    {
        if (retryDelay >= 0)
        {
            RipperSettings.RetryDelay = retryDelay;
        }

        RetryDelayDisplay = RipperSettings.RetryDelay.ToString();
    }

    public void SetMaxBackoff(int maxBackoffSeconds)
    {
        if (maxBackoffSeconds >= 0)
        {
            RipperSettings.MaxBackoffSeconds = maxBackoffSeconds;
        }

        MaxBackoffDisplay = RipperSettings.MaxBackoffSeconds.ToString();
    }

    public async Task<bool> Resume(CancellationToken cancellationToken = default)
    {
        var stateChanged = await RipperClient.Resume(cancellationToken);
        ProgressIsPaused = false;
        return stateChanged;
    }

    public async Task<bool> Pause(CancellationToken cancellationToken = default)
    {
        var stateChanged = await RipperClient.Pause(cancellationToken);
        ProgressIsPaused = true;
        return stateChanged;
    }

    /// <param name="url">The rip to skip a file in; null for the one that started first.</param>
    private async Task SkipCurrentFile(string? url, CancellationToken cancellationToken = default)
    {
        if (!await RipperClient.SkipCurrentFile(url, cancellationToken))
        {
            Notify("No file to skip", "Skip File");
        }
    }

    private Task RestartRip(string url, CancellationToken cancellationToken = default)
    {
        return SendRestart(url, cleanStart: false, cancellationToken);
    }

    /// <summary>
    ///     Rips a failed URL again on the same worker from scratch, once confirmed: its download folder and everything
    ///     saved about it are deleted first.
    /// </summary>
    private async Task CleanStartRip(string url, CancellationToken cancellationToken = default)
    {
        var message = $"Clean start {url}?\n" +
                      "Its download folder and everything saved about it (resume position, cached links, gallery " +
                      "update state) are deleted before it's ripped again on the same worker.";
        var confirmation = await ShowConfirmationDialog.Handle(new ConfirmationViewModel { Message = message });
        if (confirmation?.Confirmed != true)
        {
            return;
        }

        await SendRestart(url, cleanStart: true, cancellationToken);
    }

    private async Task SendRestart(string url, bool cleanStart, CancellationToken cancellationToken)
    {
        var title = cleanStart ? "Clean start" : "Restart rip";
        try
        {
            if (!await RipperClient.RestartRip(url, cleanStart, cancellationToken))
            {
                Notify("This rip can't be restarted anymore; select Rip to try it again", title,
                    NotificationType.Warning);
            }
        }
        catch (Exception e)
        {
            Logger.LogError(e, "Failed to restart {Url}", url);
            Notify("Couldn't restart the rip", title, NotificationType.Error);
        }
    }

    /// <param name="url">The rip whose files to show; null for the one that started first.</param>
    private async Task ViewCurrentRipFiles(string? url, CancellationToken cancellationToken = default)
    {
        CurrentRipFiles files;
        try
        {
            files = await RipperClient.GetCurrentRipFiles(url, cancellationToken);
        }
        catch (Exception e)
        {
            Logger.LogError(e, "Failed to get the files in the current rip");
            Notify("Couldn't get the files in the current rip", "Current rip", NotificationType.Error);
            return;
        }

        await ShowCurrentRipFilesDialog.Handle(new CurrentRipFilesViewModel(files,
            ct => RipperClient.GetCurrentRipFiles(url, ct)));
    }

    private void ClearProgressState()
    {
        // Called from the background rip task
        Dispatcher.UIThread.Post(() =>
        {
            ProgressCurrent = 0;
            ProgressTotal = 0;
            ProgressHasError = false;
            ProgressIsPaused = false;
            UpdateProgressDisplay();
            ProgressChanged?.Invoke(0, 0);
        });
    }

    private void SetProgressError()
    {
        //ProgressHasError = true;
        Dispatcher.UIThread.Post(() => ProgressErrored?.Invoke());
    }

    private void Notify(string message, string title = ISnackbar.DefaultTitle, NotificationType type = NotificationType.Information,
                        long expirationMs = ISnackbar.DefaultExpirationMs)
    {
        OnNotification?.Invoke(message, title, type, expirationMs);
    }
}