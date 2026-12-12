namespace NicheImageRipper.Gui.ViewModels;

/// <summary>An entry of the Logs tab's worker filter.</summary>
/// <param name="Worker">The rip worker whose lines to show, or null for every line.</param>
public sealed record LogWorkerOption(int? Worker)
{
    public static LogWorkerOption All { get; } = new((int?)null);

    public static LogWorkerOption ForWorker(int worker) => new(worker);

    public string Label => Worker is { } worker ? $"Worker {worker}" : "All workers";

    public override string ToString() => Label;
}
