using ReactiveUI;

namespace NicheImageRipper.Gui.ViewModels;

/// <summary>An entry of the Logs tab's worker filter.</summary>
/// <param name="worker">The rip worker whose lines to show, or null for every line.</param>
public sealed class LogWorkerOption(int? worker) : ViewModelBase
{
    public static LogWorkerOption All { get; } = new(null);

    public static LogWorkerOption ForWorker(int worker) => new(worker);

    public int? Worker { get; } = worker;

    /// <summary>The site the worker is ripping, or null while it's free.</summary>
    public string? Site
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(Label));
        }
    }

    public string Label => Worker is { } w ? $"Worker {w} - {Site ?? "free"}" : "All workers";

    public override string ToString() => Label;
}
