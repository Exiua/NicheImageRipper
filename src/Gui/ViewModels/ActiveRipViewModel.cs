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

    /// <param name="url">The URL being ripped.</param>
    /// <param name="skipFile">Skips the file downloading in this rip.</param>
    /// <param name="viewFiles">Shows the files this rip will download.</param>
    public ActiveRipViewModel(string url, Func<string, CancellationToken, Task> skipFile,
                              Func<string, CancellationToken, Task> viewFiles)
    {
        Url = url;
        SkipFileCommand = ReactiveCommand.CreateFromTask<CancellationToken>(ct => skipFile(url, ct));
        ViewFilesCommand = ReactiveCommand.CreateFromTask<CancellationToken>(ct => viewFiles(url, ct));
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
