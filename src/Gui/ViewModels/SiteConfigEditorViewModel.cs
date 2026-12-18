using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reactive;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using NicheImageRipper.Sdk.Configuration;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.SiteParsing;
using ReactiveUI;

namespace NicheImageRipper.Gui.ViewModels;

/// <summary>
///     Editable copy of every per-site config. Nothing is applied until the caller reads
///     <see cref="BuildSiteConfigs"/>, so cancelling the dialog leaves the real config untouched.
/// </summary>
public class SiteConfigEditorViewModel : ViewModelBase
{
    private readonly HashSet<string> _knownSiteNames;
    private readonly IReadOnlyDictionary<string, GalleryUpdateSupport> _updateSupport;
    private readonly IReadOnlyDictionary<string, SiteSettingsSchema> _settingsSchemas;
    private readonly IReadOnlyDictionary<string, ISiteLoginHandler> _loginHandlers;

    public ObservableCollection<SiteConfigEntryViewModel> Sites { get; }
    public IReadOnlyList<string> KnownSiteNames { get; }

    public SiteConfigEntryViewModel? SelectedSite
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasSelectedSite));
        }
    }

    public bool HasSelectedSite => SelectedSite is not null;

    public string NewSiteName
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = "";

    public string ErrorMessage
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "";

    public ReactiveCommand<Unit, Unit> AddSiteCommand { get; }
    public ReactiveCommand<Unit, Unit> RemoveSiteCommand { get; }

    public SiteConfigEditorViewModel()
        : this(new Dictionary<string, SiteConfig>(), [], new Dictionary<string, GalleryUpdateSupport>(),
            new Dictionary<string, SiteSettingsSchema>(), new Dictionary<string, ISiteLoginHandler>())
    {
    }

    /// <param name="updateSupport">The update strategies of each updatable site, keyed by parser name.</param>
    /// <param name="settingsSchemas">The custom settings of each site that declares them, keyed by parser name.</param>
    /// <param name="loginHandlers">The login handler of each site that can be logged in to from here, keyed by
    /// parser name.</param>
    public SiteConfigEditorViewModel(IReadOnlyDictionary<string, SiteConfig> sites, IReadOnlyList<string> knownSiteNames,
                                     IReadOnlyDictionary<string, GalleryUpdateSupport> updateSupport,
                                     IReadOnlyDictionary<string, SiteSettingsSchema> settingsSchemas,
                                     IReadOnlyDictionary<string, ISiteLoginHandler> loginHandlers)
    {
        _knownSiteNames = new HashSet<string>(knownSiteNames, StringComparer.OrdinalIgnoreCase);
        _updateSupport = new Dictionary<string, GalleryUpdateSupport>(updateSupport, StringComparer.OrdinalIgnoreCase);
        _settingsSchemas = new Dictionary<string, SiteSettingsSchema>(settingsSchemas, StringComparer.OrdinalIgnoreCase);
        _loginHandlers = new Dictionary<string, ISiteLoginHandler>(loginHandlers, StringComparer.OrdinalIgnoreCase);
        KnownSiteNames = knownSiteNames;
        Sites = new ObservableCollection<SiteConfigEntryViewModel>(
            sites.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
                 .Select(kv => CreateEntry(kv.Key, kv.Value)));
        SelectedSite = Sites.FirstOrDefault();

        var canAdd = this.WhenAnyValue(x => x.NewSiteName, name => !string.IsNullOrWhiteSpace(name));
        AddSiteCommand = ReactiveCommand.Create(AddSite, canAdd);
        var canRemove = this.WhenAnyValue(x => x.SelectedSite).Select(site => site is not null);
        RemoveSiteCommand = ReactiveCommand.Create(RemoveSelectedSite, canRemove);
    }

    private bool IsKnown(string name) => _knownSiteNames.Count == 0 || _knownSiteNames.Contains(name);

    private SiteConfigEntryViewModel CreateEntry(string name, SiteConfig config) =>
        new(name, config, IsKnown(name), _updateSupport.GetValueOrDefault(name),
            _settingsSchemas.GetValueOrDefault(name), _loginHandlers.GetValueOrDefault(name));

    private void AddSite()
    {
        var name = NewSiteName.Trim();
        if (name.Length == 0)
        {
            return;
        }

        var existing = Sites.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            SelectedSite = existing;
            NewSiteName = "";
            return;
        }

        // Use the canonical casing of a known parser name if the user typed it differently
        name = KnownSiteNames.FirstOrDefault(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)) ?? name;
        var entry = CreateEntry(name, new SiteConfig());
        var index = 0;
        while (index < Sites.Count && string.Compare(Sites[index].Name, name, StringComparison.OrdinalIgnoreCase) < 0)
        {
            index++;
        }

        Sites.Insert(index, entry);
        SelectedSite = entry;
        NewSiteName = "";
    }

    private void RemoveSelectedSite()
    {
        if (SelectedSite is null)
        {
            return;
        }

        var index = Sites.IndexOf(SelectedSite);
        Sites.RemoveAt(index);
        SelectedSite = Sites.Count == 0 ? null : Sites[Math.Min(index, Sites.Count - 1)];
    }

    /// <summary>Checks every entry; on failure selects the offending site and sets <see cref="ErrorMessage"/>.</summary>
    public bool Validate()
    {
        foreach (var site in Sites)
        {
            if (!site.TryBuild(out _, out var error))
            {
                SelectedSite = site;
                ErrorMessage = $"{site.Name}: {error}";
                return false;
            }
        }

        ErrorMessage = "";
        return true;
    }

    public Dictionary<string, SiteConfig> BuildSiteConfigs()
    {
        var result = new Dictionary<string, SiteConfig>(StringComparer.OrdinalIgnoreCase);
        foreach (var site in Sites)
        {
            if (!site.TryBuild(out var config, out var error))
            {
                throw new InvalidOperationException($"Invalid site config for {site.Name}: {error}");
            }

            result[site.Name] = config;
        }

        return result;
    }
}

public class SiteConfigEntryViewModel : ViewModelBase
{
    private static readonly JsonSerializerOptions IndentedJson = new() { WriteIndented = true };

    public string Name { get; }

    /// <summary>False when the name doesn't match any loaded parser, so the config would never be read.</summary>
    public bool IsKnownSite { get; }

    public bool HasLogin
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string Username
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string Password
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool RevealPassword
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string Key
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    /// <summary>One cookie value per line.</summary>
    public string CookiesText
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool HasOverrides
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    private static readonly FilenameScheme[] AllFilenameSchemes = Enum.GetValues<FilenameScheme>();

    public IReadOnlyList<FilenameScheme> FilenameSchemes => AllFilenameSchemes;
    public IReadOnlyList<GalleryUpdateModeOption> GalleryUpdateModeOptions => GalleryUpdateModeOption.All;
    public IReadOnlyList<MaxBackoffOption> MaxBackoffOptions => MaxBackoffOption.All;

    public FilenameScheme OverrideFilenameScheme
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string PostProcessScript
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string CustomJson
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    private readonly SiteSettingsSchema? _settingsSchema;

    /// <summary>The settings an untouched form produces; only saved for a new config when changed from these.</summary>
    private readonly JsonObject? _defaultSettings;

    private readonly bool _hadCustom;

    /// <summary>True when the site declares its custom settings, so they can be edited with a form.</summary>
    public bool HasSettingsSchema => _settingsSchema is not null;

    /// <summary>The form for the custom settings; null without a schema.</summary>
    public SiteSettingsFormViewModel? SettingsForm
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    /// <summary>Whether the custom settings are edited as raw JSON rather than with <see cref="SettingsForm"/>.</summary>
    public bool IsEditingCustomJson
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(ShowSettingsForm));
            this.RaisePropertyChanged(nameof(CustomModeButtonText));
        }
    }

    public bool ShowSettingsForm => HasSettingsSchema && !IsEditingCustomJson;
    public string CustomHeader => HasSettingsSchema ? "Site Settings:" : "Custom (JSON):";
    public string CustomModeButtonText => IsEditingCustomJson ? "Edit as Form" : "Edit as JSON";

    public string CustomError
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "";

    public ReactiveCommand<Unit, Unit> ToggleCustomJsonCommand { get; }

    private readonly ISiteLoginHandler? _loginHandler;

    /// <summary>True when the site can be logged in to from here, ahead of a rip.</summary>
    public bool HasLoginHandler => _loginHandler is not null;

    public string LogInLabel => _loginHandler?.LogInLabel ?? "";
    public string LogInTip => _loginHandler?.LogInTip ?? "";
    public string LogOutLabel => _loginHandler?.LogOutLabel ?? "";
    public string LogOutTip => _loginHandler?.LogOutTip ?? "";

    public string LoginStatus
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "Checking…";

    public bool LoginStatusIsError
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ReactiveCommand<Unit, Unit> LogInCommand { get; }
    public ReactiveCommand<Unit, Unit> LogOutCommand { get; }

    // ComboBoxes push a null SelectedItem back while their items are being (re)bound; ignore it rather than
    // losing the selection.
    public GalleryUpdateModeOption OverrideGalleryUpdateMode
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value ?? field ?? GalleryUpdateModeOption.All[0]);
    }

    public MaxBackoffOption OverrideMaxBackoff
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value ?? field ?? MaxBackoffOption.All[0]);
            this.RaisePropertyChanged(nameof(IsCustomMaxBackoff));
        }
    }

    /// <summary>Seconds for a <see cref="MaxBackoffMode.Custom"/> max backoff.</summary>
    public string OverrideMaxBackoffSeconds
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsCustomMaxBackoff => OverrideMaxBackoff.Mode == MaxBackoffMode.Custom;

    /// <summary>Bytes for <see cref="SettingsOverride.MinimumFileSize"/>; blank uses the site's default.</summary>
    public string OverrideMinimumFileSize
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public IReadOnlyList<ToggleOverrideOption> ToggleOverrideOptions => ToggleOverrideOption.All;

    public ToggleOverrideOption OverrideRemoveDuplicates
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value ?? field ?? ToggleOverrideOption.All[0]);
    }

    public ToggleOverrideOption OverrideRunPostProcessScript
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value ?? field ?? ToggleOverrideOption.All[0]);
    }

    /// <summary>The parser's default followed by every strategy it supports.</summary>
    public IReadOnlyList<GalleryUpdateStrategyOption> GalleryUpdateStrategyOptions { get; }

    /// <summary>Only parsers supporting more than one strategy have anything to choose, unless an override is set
    /// that needs clearing.</summary>
    public bool CanChooseUpdateStrategy { get; }

    public GalleryUpdateStrategyOption OverrideGalleryUpdateStrategy
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value ?? field ?? GalleryUpdateStrategyOptions[0]);
    }

    /// <param name="updateSupport">Null when the site isn't updatable (or unknown).</param>
    /// <param name="settingsSchema">Null when the site doesn't declare its custom settings (or is unknown).</param>
    /// <param name="loginHandler">Null when the site can't be logged in to from here.</param>
    public SiteConfigEntryViewModel(string name, SiteConfig config, bool isKnownSite,
                                    GalleryUpdateSupport? updateSupport = null,
                                    SiteSettingsSchema? settingsSchema = null,
                                    ISiteLoginHandler? loginHandler = null)
    {
        Name = name;
        IsKnownSite = isKnownSite;
        HasLogin = config.Login is not null;
        Username = config.Login?.Username ?? "";
        Password = config.Login?.Password ?? "";
        Key = config.Key ?? "";
        CookiesText = string.Join(Environment.NewLine, config.Cookies ?? []);
        HasOverrides = config.Overrides is not null;
        OverrideFilenameScheme = config.Overrides?.FilenameScheme ?? FilenameScheme.Original;
        OverrideGalleryUpdateMode = GalleryUpdateModeOption.For(config.Overrides?.GalleryUpdateMode);
        OverrideMaxBackoff = MaxBackoffOption.For(config.Overrides?.MaxBackoffSeconds);
        OverrideMaxBackoffSeconds = config.Overrides?.MaxBackoffSeconds is > 0 and var seconds ? seconds.ToString() : "";
        OverrideMinimumFileSize = config.Overrides?.MinimumFileSize?.ToString() ?? "";
        OverrideRemoveDuplicates = ToggleOverrideOption.For(config.Overrides?.RemoveDuplicates);
        OverrideRunPostProcessScript = ToggleOverrideOption.For(config.Overrides?.RunPostProcessScript);
        CanChooseUpdateStrategy = updateSupport is { Supported.Count: > 1 } || config.Overrides?.GalleryUpdateStrategy is not null;
        GalleryUpdateStrategyOptions = GalleryUpdateStrategyOption.For(updateSupport, config.Overrides?.GalleryUpdateStrategy);
        OverrideGalleryUpdateStrategy = GalleryUpdateStrategyOptions.First(o =>
            o.Strategy == config.Overrides?.GalleryUpdateStrategy);
        PostProcessScript = config.PostProcessScript ?? "";
        CustomJson = config.Custom is { } custom ? JsonSerializer.Serialize(custom, IndentedJson) : "";
        _hadCustom = config.Custom is not null;
        ToggleCustomJsonCommand = ReactiveCommand.Create(ToggleCustomJson);
        _loginHandler = loginHandler;
        // One flag for both, so neither starts while the other is running
        var loginIdle = new BehaviorSubject<bool>(true);
        LogInCommand = ReactiveCommand.CreateFromTask(LogInAsync, loginIdle);
        LogOutCommand = ReactiveCommand.CreateFromTask(LogOutAsync, loginIdle);
        LogInCommand.IsExecuting.CombineLatest(LogOutCommand.IsExecuting, (a, b) => !a && !b).Subscribe(loginIdle);
        if (loginHandler is not null)
        {
            _ = RunLoginActionAsync(() => loginHandler.GetStatusAsync());
        }

        if (settingsSchema is null)
        {
            IsEditingCustomJson = true;
            return;
        }

        _settingsSchema = settingsSchema;
        new SiteSettingsFormViewModel(settingsSchema.Fields, null).TryBuild(out var defaults, out _);
        _defaultSettings = defaults;
        // Custom JSON that isn't an object can't be shown as a form, so it's left as JSON for the user to fix
        if (TryParseCustomJson(out var settings, out var error))
        {
            SettingsForm = new SiteSettingsFormViewModel(settingsSchema.Fields, settings);
        }
        else
        {
            CustomError = error!;
            IsEditingCustomJson = true;
        }
    }

    /// <summary>Logs in with the values currently in the editor, so they don't have to be saved first.</summary>
    private async Task LogInAsync()
    {
        if (!TryBuild(out var config, out var error))
        {
            LoginStatus = error ?? "Invalid config";
            LoginStatusIsError = true;
            return;
        }

        LoginStatus = "Logging in…";
        LoginStatusIsError = false;
        await RunLoginActionAsync(() => _loginHandler!.LoginAsync(config));
    }

    private async Task LogOutAsync()
    {
        LoginStatus = "Logging out…";
        LoginStatusIsError = false;
        await RunLoginActionAsync(() => _loginHandler!.LogoutAsync());
    }

    private async Task RunLoginActionAsync(Func<Task<string>> action)
    {
        try
        {
            // Off the UI thread, since the handler's prompts need it free to show
            LoginStatus = await Task.Run(action);
            LoginStatusIsError = false;
        }
        catch (Exception e)
        {
            LoginStatus = e.Message;
            LoginStatusIsError = true;
        }
    }

    private void ToggleCustomJson()
    {
        if (_settingsSchema is null)
        {
            return;
        }

        string? error = null;
        if (IsEditingCustomJson)
        {
            if (!TryParseCustomJson(out var settings, out error))
            {
                CustomError = error!;
                return;
            }

            SettingsForm = new SiteSettingsFormViewModel(_settingsSchema.Fields, settings);
            IsEditingCustomJson = false;
        }
        else
        {
            if (SettingsForm is null || !SettingsForm.TryBuild(out var settings, out error))
            {
                CustomError = error ?? "";
                return;
            }

            CustomJson = settings.ToJsonString(IndentedJson);
            IsEditingCustomJson = true;
        }

        CustomError = "";
    }

    /// <summary>Parses <see cref="CustomJson"/> as an object; blank gives a null <paramref name="settings"/>.</summary>
    private bool TryParseCustomJson(out JsonObject? settings, out string? error)
    {
        settings = null;
        error = null;
        if (string.IsNullOrWhiteSpace(CustomJson))
        {
            return true;
        }

        try
        {
            settings = JsonNode.Parse(CustomJson) as JsonObject;
            if (settings is null)
            {
                error = "Custom JSON must be an object to edit it as a form";
                return false;
            }

            return true;
        }
        catch (JsonException e)
        {
            error = $"Custom JSON is invalid: {e.Message}";
            return false;
        }
    }

    private bool TryBuildCustom(out JsonElement? custom, out string? error)
    {
        custom = null;
        if (IsEditingCustomJson || SettingsForm is null)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(CustomJson))
            {
                return true;
            }

            try
            {
                using var document = JsonDocument.Parse(CustomJson);
                custom = document.RootElement.Clone();
                return true;
            }
            catch (JsonException e)
            {
                error = $"Custom JSON is invalid: {e.Message}";
                return false;
            }
        }

        if (!SettingsForm.TryBuild(out var settings, out error))
        {
            return false;
        }

        // Don't add untouched defaults to a config that had no custom settings
        if (!_hadCustom && JsonNode.DeepEquals(settings, _defaultSettings))
        {
            return true;
        }

        custom = JsonSerializer.SerializeToElement(settings);
        return true;
    }

    public bool TryBuild(out SiteConfig config, out string? error)
    {
        config = new SiteConfig();

        if (!TryBuildCustom(out var custom, out error))
        {
            return false;
        }

        config.Custom = custom;

        if (HasLogin)
        {
            config.Login = new Credentials { Username = Username, Password = Password };
        }

        if (HasOverrides)
        {
            int? maxBackoffSeconds = null;
            switch (OverrideMaxBackoff.Mode)
            {
                case MaxBackoffMode.Off:
                    maxBackoffSeconds = 0;
                    break;
                case MaxBackoffMode.Custom:
                    if (!int.TryParse(OverrideMaxBackoffSeconds, out var seconds) || seconds < 1)
                    {
                        error = "Max backoff must be a whole number of seconds, at least 1 (choose Off to disable it)";
                        return false;
                    }

                    maxBackoffSeconds = seconds;
                    break;
            }

            long? minimumFileSize = null;
            if (!string.IsNullOrWhiteSpace(OverrideMinimumFileSize))
            {
                if (!long.TryParse(OverrideMinimumFileSize, out var bytes) || bytes < 0)
                {
                    error = "Minimum file size must be a whole number of bytes, at least 0 (leave blank for the default)";
                    return false;
                }

                minimumFileSize = bytes;
            }

            config.Overrides = new SettingsOverride
            {
                FilenameScheme = OverrideFilenameScheme,
                GalleryUpdateMode = OverrideGalleryUpdateMode.Mode,
                GalleryUpdateStrategy = OverrideGalleryUpdateStrategy.Strategy,
                MaxBackoffSeconds = maxBackoffSeconds,
                MinimumFileSize = minimumFileSize,
                RemoveDuplicates = OverrideRemoveDuplicates.Value,
                RunPostProcessScript = OverrideRunPostProcessScript.Value,
            };
        }

        config.Key = NullIfBlank(Key);
        config.PostProcessScript = NullIfBlank(PostProcessScript);

        var cookies = CookiesText.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        config.Cookies = cookies.Length == 0 ? null : cookies;

        return true;
    }

    private static string? NullIfBlank(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>A per-site gallery update mode choice; a null <see cref="Mode"/> inherits the global setting.</summary>
public sealed record GalleryUpdateModeOption(GalleryUpdateMode? Mode)
{
    public static IReadOnlyList<GalleryUpdateModeOption> All { get; } =
        [new((GalleryUpdateMode?)null), ..Enum.GetValues<GalleryUpdateMode>().Select(mode => new GalleryUpdateModeOption(mode))];

    public static GalleryUpdateModeOption For(GalleryUpdateMode? mode) => All.FirstOrDefault(o => o.Mode == mode) ?? All[0];

    public override string ToString() => Mode?.ToString() ?? "Use global setting";
}

/// <summary>A per-site on/off choice; a null <see cref="Value"/> inherits the global setting.</summary>
public sealed record ToggleOverrideOption(bool? Value, string Label)
{
    public static IReadOnlyList<ToggleOverrideOption> All { get; } =
    [
        new(null, "Use global setting"),
        new(true, "On"),
        new(false, "Off"),
    ];

    public static ToggleOverrideOption For(bool? value) => All.FirstOrDefault(o => o.Value == value) ?? All[0];

    public override string ToString() => Label;
}

public enum MaxBackoffMode
{
    Global,
    Custom,
    Off,
}

/// <summary>
///     A per-site max backoff choice, stored as <see cref="SettingsOverride.MaxBackoffSeconds"/>: null for
///     <see cref="MaxBackoffMode.Global"/>, 0 for <see cref="MaxBackoffMode.Off"/>, otherwise the custom seconds.
/// </summary>
public sealed record MaxBackoffOption(MaxBackoffMode Mode, string Label)
{
    public static IReadOnlyList<MaxBackoffOption> All { get; } =
    [
        new(MaxBackoffMode.Global, "Use global setting"),
        new(MaxBackoffMode.Custom, "Custom"),
        new(MaxBackoffMode.Off, "Off (don't back off)"),
    ];

    public static MaxBackoffOption For(int? seconds) => seconds switch
    {
        null => All[0],
        <= 0 => All[2],
        _ => All[1],
    };

    public override string ToString() => Label;
}

/// <summary>A per-site gallery update strategy choice; a null <see cref="Strategy"/> uses the parser's default.</summary>
public sealed record GalleryUpdateStrategyOption(GalleryUpdateStrategy? Strategy, string Label)
{
    /// <summary>
    ///     The parser default followed by each supported strategy. A <paramref name="current"/> override the parser
    ///     doesn't support is listed too, so opening and saving the editor doesn't silently drop it.
    /// </summary>
    public static IReadOnlyList<GalleryUpdateStrategyOption> For(GalleryUpdateSupport? support,
                                                                 GalleryUpdateStrategy? current)
    {
        var options = new List<GalleryUpdateStrategyOption>
        {
            new(null, support is null ? "Parser default" : $"Parser default ({support.Default})"),
        };
        options.AddRange((support?.Supported ?? []).Select(s => new GalleryUpdateStrategyOption(s, s.ToString())));
        if (current is { } strategy && options.All(o => o.Strategy != strategy))
        {
            options.Add(new GalleryUpdateStrategyOption(strategy, $"{strategy} (not supported)"));
        }

        return options;
    }

    public override string ToString() => Label;
}
