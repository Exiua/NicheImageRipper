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

    public ReactiveCommand<CancellationToken, Unit> SkipFileCommand { get; }
    public ReactiveCommand<CancellationToken, Unit> ViewFilesCommand { get; }
    public ReactiveCommand<Unit, Unit> ShowLogsCommand { get; }

    /// <param name="url">The URL being ripped.</param>
    /// <param name="skipFile">Skips the file downloading in this rip.</param>
    /// <param name="viewFiles">Shows the files this rip will download.</param>
    /// <param name="showLogs">Filters the Logs tab to a worker.</param>
    public ActiveRipViewModel(string url, Func<string, CancellationToken, Task> skipFile,
                              Func<string, CancellationToken, Task> viewFiles, Action<int> showLogs)
    {
        Url = url;
        SkipFileCommand = ReactiveCommand.CreateFromTask<CancellationToken>(ct => skipFile(url, ct));
        ViewFilesCommand = ReactiveCommand.CreateFromTask<CancellationToken>(ct => viewFiles(url, ct));
        ShowLogsCommand = ReactiveCommand.Create(() => showLogs(Worker),
            this.WhenAnyValue(x => x.Worker, worker => worker > 0));
    }

    public void SetProgress(int current, int total)
    {
        ProgressCurrent = Math.Max(current, 0);
        ProgressTotal = Math.Max(total, 0);
        // Before the first file is counted (e.g. while the page is being parsed) there's nothing to measure
        IsProgressIndeterminate = ProgressTotal == 0;
        ProgressPercent = ProgressTotal == 0 ? 0 : Math.Min(100, ProgressCurrent * 100.0 / ProgressTotal);
        ProgressText = ProgressTotal == 0 ? "Preparing…" : $"{ProgressCurrent} of {ProgressTotal} files";
    }
}
