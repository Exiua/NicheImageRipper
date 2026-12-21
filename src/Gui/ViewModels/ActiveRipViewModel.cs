using System;
using System.Reactive;
using System.Threading;
using System.Threading.Tasks;
using ReactiveUI;

namespace NicheImageRipper.Gui.ViewModels;

/// <summary>One URL being ripped, shown as a card with its own progress bar.</summary>
public class ActiveRipViewModel : ViewModelBase
{
    public string Url { get; }

    /// <summary>The worker ripping it; 0 until the next queue update says, when its progress arrived first.</summary>
    public int Worker
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(WorkerLabel));
            this.RaisePropertyChanged(nameof(HasWorker));
        }
    }

    public bool HasWorker => Worker > 0;

    public string WorkerLabel => HasWorker ? $"W{Worker}" : "";

    public int ProgressCurrent { get; private set; }

    /// <summary>Files to download; 0 while the URL is still being parsed.</summary>
    public int ProgressTotal { get; private set; }

    public double ProgressPercent
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsProgressIndeterminate
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = true;

    public string ProgressText
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "Preparing…";

    /// <summary>Whether the rip failed every attempt, leaving its worker waiting for a restart.</summary>
    public bool Failed
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    /// <summary>Why the rip failed, while <see cref="Failed"/>.</summary>
    public string? Error
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ReactiveCommand<CancellationToken, Unit> SkipFileCommand { get; }
    public ReactiveCommand<CancellationToken, Unit> RestartCommand { get; }
    public ReactiveCommand<CancellationToken, Unit> CleanStartCommand { get; }
    public ReactiveCommand<CancellationToken, Unit> ViewFilesCommand { get; }
    public ReactiveCommand<Unit, Unit> ShowLogsCommand { get; }

    /// <param name="url">The URL being ripped.</param>
    /// <param name="skipFile">Skips the file downloading in this rip.</param>
    /// <param name="viewFiles">Shows the files this rip will download.</param>
    /// <param name="showLogs">Filters the Logs tab to a worker.</param>
    /// <param name="restart">Starts this rip again after it failed.</param>
    /// <param name="cleanStart">Starts this rip again from scratch after it failed.</param>
    public ActiveRipViewModel(string url, Func<string, CancellationToken, Task> skipFile,
                              Func<string, CancellationToken, Task> viewFiles, Action<int> showLogs,
                              Func<string, CancellationToken, Task> restart,
                              Func<string, CancellationToken, Task> cleanStart)
    {
        Url = url;
        SkipFileCommand = ReactiveCommand.CreateFromTask<CancellationToken>(ct => skipFile(url, ct));
        RestartCommand = ReactiveCommand.CreateFromTask<CancellationToken>(ct => restart(url, ct),
            this.WhenAnyValue(x => x.Failed));
        CleanStartCommand = ReactiveCommand.CreateFromTask<CancellationToken>(ct => cleanStart(url, ct),
            this.WhenAnyValue(x => x.Failed));
        ViewFilesCommand = ReactiveCommand.CreateFromTask<CancellationToken>(ct => viewFiles(url, ct));
        ShowLogsCommand = ReactiveCommand.Create(() => showLogs(Worker),
            this.WhenAnyValue(x => x.Worker, worker => worker > 0));
    }

    public void SetProgress(int current, int total)
    {
        ProgressCurrent = Math.Max(current, 0);
        ProgressTotal = Math.Max(total, 0);
        ProgressPercent = ProgressTotal == 0 ? 0 : Math.Min(100, ProgressCurrent * 100.0 / ProgressTotal);
        UpdateProgressDisplay();
    }

    public void SetFailed(bool failed, string? error)
    {
        Failed = failed;
        Error = failed ? error : null;
        UpdateProgressDisplay();
    }

    private void UpdateProgressDisplay()
    {
        // Before the first file is counted (e.g. while the page is being parsed) there's nothing to measure
        IsProgressIndeterminate = !Failed && ProgressTotal == 0;
        if (Failed)
        {
            ProgressText = ProgressTotal == 0 ? "Failed" : $"Failed at {ProgressCurrent} of {ProgressTotal} files";
            return;
        }

        ProgressText = ProgressTotal == 0 ? "Preparing…" : $"{ProgressCurrent} of {ProgressTotal} files";
    }
}
