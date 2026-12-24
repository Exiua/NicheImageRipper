using System;
using System.Collections.Generic;
using System.Linq;
using System.Reactive;
using System.Reactive.Disposables;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Notifications;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.ReactiveUI;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.Logging;
using NicheImageRipper.Core.Enums;
using NicheImageRipper.Core.DataStructures;
using NicheImageRipper.Core.History;
using NicheImageRipper.Gui.Services;
using NicheImageRipper.Gui.Services.Shared;
using NicheImageRipper.Gui.ViewModels;
using NicheImageRipper.Sdk.Configuration;
using NicheImageRipper.Sdk.Enums;
using ReactiveUI;

namespace NicheImageRipper.Gui.Views;
public partial class MainWindow : ReactiveWindow<MainWindowViewModelBase>
{
    private readonly ITaskbarProgressService _taskbarProgressService;
    private DataGridColumn? _historyContextColumn;
    private IntPtr _windowHandle;
    private readonly ILogger<MainWindow> _logger;
    private readonly ISnackbar _snackbar;
    public MainWindow(MainWindowViewModelBase viewModel, ITaskbarProgressService taskbarProgressService, ILogger<MainWindow> logger)
    {
        var manager = new WindowNotificationManager(this)
        {
            Position = NotificationPosition.BottomCenter,
            MaxItems = 3,
        };
        _snackbar = new Snackbar(manager);
        _taskbarProgressService = taskbarProgressService;
        _logger = logger;
        DataContext = viewModel;
        // Needs to be called after DataContext is set otherwise it messes up initial values for components and callbacks
        InitializeComponent();
        TitleBarTheme.Attach(this);
        Focusable = true;
        HistoryGrid.AddHandler(PointerPressedEvent, HistoryGrid_OnPointerPressed, RoutingStrategies.Tunnel,
            handledEventsToo: true);
        viewModel.OnNotification += Show;
        _logRefreshTimer = new DispatcherTimer(LogRefreshInterval, DispatcherPriority.Background,
            (_, _) => RefreshLogText());
        viewModel.ProgressChanged += (_, _) => UpdateTaskbarProgress();
        // A (0, 0) progress event means both "parsing" and "done", so follow the same state as the in-app bar
        viewModel.WhenAnyValue(x => x.IsProgressIndeterminate).Subscribe(_ => UpdateTaskbarProgress());
        viewModel.ProgressErrored += () =>
        {
            if (_windowHandle == IntPtr.Zero)
            {
                return;
            }

            _taskbarProgressService.SetError(_windowHandle);
        };
        Closing += OnClosing;
        Opened += OnOpened;
        this.WhenActivated(disposables =>
        {
            ViewModel!.ShowConfirmationDialog.RegisterHandler((vm) => DoShowDialogAsync(vm)).DisposeWith(disposables);
            ViewModel!.ShowSiteConfigDialog.RegisterHandler(DoShowSiteConfigDialogAsync).DisposeWith(disposables);
            ViewModel!.ShowSkipRulesDialog.RegisterHandler(DoShowSkipRulesDialogAsync).DisposeWith(disposables);
            ViewModel!.ShowUnfinishedUrlsDialog.RegisterHandler(DoShowUnfinishedUrlsDialogAsync).DisposeWith(disposables);
            ViewModel!.ShowCurrentRipFilesDialog.RegisterHandler(DoShowCurrentRipFilesDialogAsync).DisposeWith(disposables);
            ViewModel!.CloseWindow.RegisterHandler(context =>
            {
                context.SetOutput(Unit.Default);
                Close();
            }).DisposeWith(disposables);
        });
    // this.WhenActivated(disposables =>
    // {
    //     ViewModel!.WhenAnyValue(x => x.ProgressCurrent, x => x.ProgressTotal)
    //         .Subscribe(tuple =>
    //         {
    //             var (current, total) = tuple;
    //
    //             if (_windowHandle == IntPtr.Zero)
    //             {
    //                 return;
    //             }
    //
    //             if (total == 0)
    //             {
    //                 _taskbarProgressService.ClearProgress(_windowHandle);
    //             }
    //             else
    //             {
    //                 _taskbarProgressService.SetProgress(_windowHandle, current, total);
    //             }
    //         })
    //         .DisposeWith(disposables);
    //
    //     ViewModel!.WhenAnyValue(x => x.ProgressHasError)
    //         .Subscribe(hasError =>
    //         {
    //             if (_windowHandle == IntPtr.Zero)
    //             {
    //                 return;
    //             }
    //
    //             if (hasError)
    //             {
    //                 _taskbarProgressService.SetError(_windowHandle);
    //             }
    //             else if (ViewModel.ProgressTotal == 0)
    //             {
    //                 _taskbarProgressService.ClearProgress(_windowHandle);
    //             }
    //             else if (ViewModel.ProgressIsPaused)
    //             {
    //                 _taskbarProgressService.SetPaused(_windowHandle);
    //             }
    //             else
    //             {
    //                 _taskbarProgressService.SetProgress(
    //                     _windowHandle,
    //                     ViewModel.ProgressCurrent,
    //                     ViewModel.ProgressTotal);
    //             }
    //         })
    //         .DisposeWith(disposables);
    //
    //     ViewModel!.WhenAnyValue(x => x.ProgressIsPaused)
    //         .Subscribe(isPaused =>
    //         {
    //             if (_windowHandle == IntPtr.Zero || ViewModel.ProgressTotal == 0 || ViewModel.ProgressHasError)
    //             {
    //                 return;
    //             }
    //
    //             if (isPaused)
    //             {
    //                 _taskbarProgressService.SetPaused(_windowHandle);
    //             }
    //             else
    //             {
    //                 _taskbarProgressService.SetProgress(
    //                     _windowHandle,
    //                     ViewModel.ProgressCurrent,
    //                     ViewModel.ProgressTotal);
    //             }
    //         })
    //         .DisposeWith(disposables);
    // });
    }

    private void UpdateTaskbarProgress()
    {
        var viewModel = ViewModel;
        if (_windowHandle == IntPtr.Zero || viewModel is null)
        {
            return;
        }

        if (viewModel.IsProgressIndeterminate)
        {
            _taskbarProgressService.SetProgress(_windowHandle, 0, 0);
        }
        else if (viewModel.ProgressTotal == 0)
        {
            _taskbarProgressService.ClearProgress(_windowHandle);
        }
        else
        {
            _taskbarProgressService.SetProgress(_windowHandle, viewModel.ProgressCurrent, viewModel.ProgressTotal);
        }
    }

    private async void OnOpened(object? sender, EventArgs e)
    {
        _windowHandle = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        _taskbarProgressService.Initialize();
        _logRefreshTimer.Start();
        try
        {
            await ViewModel!.StartAsync();
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to initialize");
        }
    }

    private static readonly TimeSpan SaveOnCloseTimeout = TimeSpan.FromSeconds(30);
    private bool _savedForClose;

    /// <summary>
    ///     Holds the first close back until saving has finished (it can await disk I/O mid-rip, or an HTTP request in
    ///     thin mode), then disposes the ripper and closes for real. Capped so a stuck save can't keep the app open.
    /// </summary>
    private async void OnClosing(object? sender, WindowClosingEventArgs windowClosingEventArgs)
    {
        if (_savedForClose)
        {
            return;
        }

        windowClosingEventArgs.Cancel = true;
        _savedForClose = true;
        _logRefreshTimer.Stop();
        try
        {
            await ViewModel!.SaveDataAsync().WaitAsync(SaveOnCloseTimeout);
        }
        catch (TimeoutException)
        {
            _logger.LogWarning("Saving took longer than {Timeout}; closing without waiting further", SaveOnCloseTimeout);
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Failed to save data while closing");
        }
        finally
        {
            ViewModel!.Cleanup();
            Close();
        }
    }

    private bool _paused;

    /// <summary>How often the log view picks up new entries, batching bursts of log events into one redraw.</summary>
    private static readonly TimeSpan LogRefreshInterval = TimeSpan.FromMilliseconds(200);
    private readonly DispatcherTimer _logRefreshTimer;
    private ScrollViewer? _logScrollViewer;
    private long _renderedLogVersion = -1;

    /// <summary>
    ///     Polled by a timer instead of re-rendering per log line, which kept the UI thread busy during heavy logging.
    ///     Updates are held while the user is scrolled up or has text selected, so the log doesn't jump under them.
    /// </summary>
    private void RefreshLogText()
    {
        var source = ViewModel!.LogTextSource;
        var version = source.Version;
        if (version == _renderedLogVersion)
        {
            LogPausedText.IsVisible = false;
            return;
        }

        _logScrollViewer ??= LogTextBox.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
        var atBottom = _logScrollViewer is null ||
                       _logScrollViewer.Offset.Y >= _logScrollViewer.Extent.Height - _logScrollViewer.Viewport.Height - 2;
        var hasSelection = LogTextBox.SelectionStart != LogTextBox.SelectionEnd;
        var hasText = !string.IsNullOrEmpty(LogTextBox.Text);
        if (hasText && (!atBottom || hasSelection))
        {
            LogPausedText.IsVisible = true;
            return;
        }

        LogPausedText.IsVisible = false;
        _renderedLogVersion = version;
        var text = source.GetText();
        LogTextBox.Text = text;
        // Start of the last line, so it scrolls to the bottom without scrolling right to the end of a long line
        LogTextBox.CaretIndex = text.LastIndexOf('\n', Math.Max(text.Length - 2, 0)) + 1;
    }

    private async void SelectFolder(object? sender, RoutedEventArgs routedEventArgs)
    {
        try
        {
            var folder = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Select Directory", SuggestedStartLocation = await StorageProvider.TryGetFolderFromPathAsync(ViewModel!.SavePath) });
            if (folder.Count == 0)
            {
                return;
            }

            var path = Uri.UnescapeDataString(folder[0].Path.AbsolutePath);
            _logger.LogDebug("Selected folder: {folder}", path);
            ViewModel!.SavePath = path;
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Failed to open folder picker");
        }
    }

    private async void SelectFfmpeg(object? sender, RoutedEventArgs routedEventArgs)
    {
        try
        {
            var currentDirectory = System.IO.Path.GetDirectoryName(ViewModel!.FfmpegPath);
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Select ffmpeg",
                AllowMultiple = false,
                SuggestedStartLocation = string.IsNullOrEmpty(currentDirectory)
                    ? null
                    : await StorageProvider.TryGetFolderFromPathAsync(currentDirectory),
            });
            if (files.Count == 0)
            {
                return;
            }

            ViewModel!.FfmpegPath = files[0].TryGetLocalPath() ?? Uri.UnescapeDataString(files[0].Path.AbsolutePath);
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Failed to open file picker");
        }
    }

    private async void PreviousHistoryPage(object? sender, RoutedEventArgs e)
    {
        try
        {
            await ViewModel!.PreviousHistoryPage();
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to load previous history page");
        }
    }

    private async void NextHistoryPage(object? sender, RoutedEventArgs e)
    {
        try
        {
            await ViewModel!.NextHistoryPage();
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to load next history page");
        }
    }

    private async void UpdateCurrentHistoryPage(object? sender, RoutedEventArgs e)
    {
        try
        {
            await ViewModel!.GoToEnteredHistoryPage();
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to refresh history page");
        }
    }

    private async void UpdateCurrentHistoryPageWithFilter(object? send, RoutedEventArgs e)
    {
        try
        {
            await ViewModel!.ApplyHistoryFilter();
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to apply history filter");
        }
    }

    private async void ClearHistoryFilter(object? sender, RoutedEventArgs e)
    {
        try
        {
            await ViewModel!.ClearHistoryFilter();
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to clear history filter");
        }
    }

    private void ValidateNumericValue(object? sender, RoutedEventArgs e)
    {
        var textBox = (TextBox)sender!;
        var rawValue = textBox.Text;
        if (!int.TryParse(rawValue, out var value) || value < 0)
        {
            value = -1;
        }

        switch (textBox.Name)
        {
            case "MaxRetriesTextBox":
                ViewModel!.SetMaxRetries(value);
                break;
            case "MaxConcurrentRipsTextBox":
                ViewModel!.SetMaxConcurrentRips(value);
                break;
            case "RetryDelayTextBox":
                ViewModel!.SetRetryDelay(value);
                break;
            case "MaxBackoffTextBox":
                ViewModel!.SetMaxBackoff(value);
                break;
        }
    }

    private async Task DoShowDialogAsync(IInteractionContext<ConfirmationViewModel, ConfirmationViewModel?> interaction, CancellationToken cancellationToken = default)
    {
        var dialog = new ConfirmationWindow
        {
            DataContext = interaction.Input
        };
        var result = await dialog.ShowDialog<ConfirmationViewModel?>(this);
        interaction.SetOutput(result);
    }

    private async Task DoShowSiteConfigDialogAsync(IInteractionContext<SiteConfigEditorViewModel, bool> interaction)
    {
        var dialog = new SiteConfigWindow
        {
            DataContext = interaction.Input
        };
        var result = await dialog.ShowDialog<bool?>(this);
        interaction.SetOutput(result ?? false);
    }

    private async Task DoShowSkipRulesDialogAsync(IInteractionContext<SkipRulesEditorViewModel, bool> interaction)
    {
        var dialog = new SkipRulesWindow
        {
            DataContext = interaction.Input
        };
        var result = await dialog.ShowDialog<bool?>(this);
        interaction.SetOutput(result ?? false);
    }

    private async Task DoShowUnfinishedUrlsDialogAsync(IInteractionContext<UnfinishedUrlsViewModel, string?> interaction)
    {
        var dialog = new UnfinishedUrlsWindow
        {
            DataContext = interaction.Input
        };
        var result = await dialog.ShowDialog<string?>(this);
        interaction.SetOutput(result);
    }

    private async Task DoShowCurrentRipFilesDialogAsync(IInteractionContext<CurrentRipFilesViewModel, Unit> interaction)
    {
        var dialog = new CurrentRipFilesWindow
        {
            DataContext = interaction.Input
        };
        await dialog.ShowDialog(this);
        interaction.SetOutput(Unit.Default);
    }

    private void OnUrlInput(object? sender, TextChangedEventArgs textChangedEventArgs)
    {
        var textBox = sender as TextBox;
        if (textBox?.Text is null)
        {
            return;
        }

        var urlInput = textBox.Text;
        urlInput = urlInput.Replace("\n", "").Replace("\r", "");
        GridBackground.Focus();
        DispatcherTimer.RunOnce(() =>
        {
            ViewModel!.UrlInput = urlInput;
            textBox.Focus();
        }, TimeSpan.FromMilliseconds(10));
    }

    private void OnHistoryColumnWidthChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e is not AvaloniaPropertyChangedEventArgs<DataGridLength> dataGridLengthArgs || sender is not DataGridTextColumn column || ViewModel is null)
        {
            return;
        }

        switch (column.Tag)
        {
            case "HistoryName":
                ViewModel.GuiSettings.NameWidth = dataGridLengthArgs.NewValue.Value.Value;
                break;
            case "HistoryUrl":
                ViewModel.GuiSettings.UrlWidth = dataGridLengthArgs.NewValue.Value.Value;
                break;
            case "HistoryDate":
                ViewModel.GuiSettings.DateWidth = dataGridLengthArgs.NewValue.Value.Value;
                break;
            case "HistoryCount":
                ViewModel.GuiSettings.CountWidth = dataGridLengthArgs.NewValue.Value.Value;
                break;
            default:
                _logger.LogWarning("Unknown column tag: {tag}", column.Tag);
                break;
        }
    }

    private void HistoryDataGrid_OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.C || !e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            return;
        }

        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            CopyHistory(FormatHistoryRow);
        }
        else
        {
            var column = HistoryGrid.CurrentColumn;
            CopyHistory(entry => HistoryColumnValue(entry, column));
        }

        e.Handled = true;
    }

    private void HistoryGrid_OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(HistoryGrid).Properties.IsRightButtonPressed ||
            e.Source is not Visual source)
        {
            return;
        }

        var row = source.FindAncestorOfType<DataGridRow>(includeSelf: true);
        var cell = source.FindAncestorOfType<DataGridCell>(includeSelf: true);
        if (row?.DataContext is not HistoryEntry entry)
        {
            return;
        }

        _historyContextColumn = cell is null
            ? null
            : HistoryGrid.Columns.FirstOrDefault(c => ReferenceEquals(c.GetCellContent(row), cell.Content));

        // Right-clicking a row outside the selection acts on that row alone, like a file manager
        if (!HistoryGrid.SelectedItems.Contains(entry))
        {
            HistoryGrid.SelectedItem = entry;
        }
    }

    private void CopyHistoryCell_OnClick(object? sender, RoutedEventArgs e)
    {
        var column = _historyContextColumn ?? HistoryGrid.CurrentColumn;
        CopyHistory(entry => HistoryColumnValue(entry, column));
    }

    private void CopyHistoryUrl_OnClick(object? sender, RoutedEventArgs e) => CopyHistory(entry => entry.Url);

    private void CopyHistoryName_OnClick(object? sender, RoutedEventArgs e) =>
        CopyHistory(entry => entry.DirectoryName);

    private void CopyHistoryRow_OnClick(object? sender, RoutedEventArgs e) => CopyHistory(FormatHistoryRow);

    private void CopyHistory(Func<HistoryEntry, string> selector)
    {
        var history = ViewModel!.History;
        var entries = HistoryGrid.SelectedItems.OfType<HistoryEntry>()
                                 .OrderBy(history.IndexOf)
                                 .Select(selector)
                                 .ToList();
        CopyLines(entries);
    }

    private static string FormatHistoryRow(HistoryEntry entry) =>
        string.Join('\t', entry.DirectoryName, entry.Url, entry.Date, entry.NumUrls);

    private static string HistoryColumnValue(HistoryEntry entry, DataGridColumn? column) =>
        (column?.Tag as string) switch
        {
            "HistoryName" => entry.DirectoryName,
            "HistoryDate" => entry.Date.ToString(),
            "HistoryCount" => entry.NumUrls.ToString(),
            // The URL column, the Action column and no column at all
            _ => entry.Url
        };

    private void UrlQueue_OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.C && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            CopySelectedQueueUrls();
            e.Handled = true;
        }
    }

    private void CopyQueueUrls_OnClick(object? sender, RoutedEventArgs e) => CopySelectedQueueUrls();

    private void CopyAllQueueUrls_OnClick(object? sender, RoutedEventArgs e) => CopyLines(ViewModel!.UrlQueue.ToList());

    private void CopySelectedQueueUrls()
    {
        var queue = ViewModel!.UrlQueue;
        // SelectedUrls is in click order; copy in queue order instead
        CopyLines(ViewModel.SelectedUrls.OrderBy(queue.IndexOf).ToList());
    }

    private async void CopyLines(IReadOnlyCollection<string> lines)
    {
        if (lines.Count == 0 || Clipboard is null)
        {
            return;
        }

        try
        {
            await Clipboard.SetTextAsync(string.Join(Environment.NewLine, lines));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to copy to the clipboard");
        }
    }

    private void PlayPauseButton_OnClick(object? sender, RoutedEventArgs e)
    {
        PlayPauseToggle();
    }

    private async void PlayPauseToggle()
    {
        try
        {
            if (_paused)
            {
                await Play();
                _paused = false;
            }
            else
            {
                await Pause();
                _paused = true;
            }
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Failed to toggle play/pause");
        }
    }

    private async Task Play(CancellationToken cancellationToken = default)
    {
        var iconFound = this.TryGetResource("PauseButtonIcon", out var icon);
        if (iconFound)
        {
            PlayPauseButtonIcon.Data = (StreamGeometry)icon!;
        }

        bool playing;
        if (ViewModel is null)
        {
            playing = false;
        }
        else
        {
            playing = await ViewModel.Resume(cancellationToken: cancellationToken);
        }

        _paused = !playing;
    }

    private async Task Pause(CancellationToken cancellationToken = default)
    {
        var iconFound = this.TryGetResource("PlayButtonIcon", out var icon);
        if (iconFound)
        {
            PlayPauseButtonIcon.Data = (StreamGeometry)icon!;
        }

        bool paused;
        if (ViewModel is null)
        {
            paused = false;
        }
        else
        {
            paused = await ViewModel.Pause(cancellationToken: cancellationToken);
        }

        _paused = paused;
    }

    private void Show(string message, string title = ISnackbar.DefaultTitle, NotificationType type = NotificationType.Information, long expirationMs = ISnackbar.DefaultExpirationMs)
    {
        Dispatcher.UIThread.Post(() =>
        {
            _snackbar.Show(message, title, type, expirationMs);
        });
    }
}