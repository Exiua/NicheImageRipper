using NicheImageRipper.Gui.Models;

namespace NicheImageRipper.Gui.Services;

public interface ILogTextSource
{
    /// <summary>
    ///     Incremented whenever the rendered text would change (new entry, clear, or display option change), so the
    ///     view can poll cheaply and only re-render when needed instead of once per log line.
    /// </summary>
    long Version { get; }

    /// <summary>Prefix each line with its time and level (the log file always has these).</summary>
    bool ShowTimestampAndLevel { get; set; }

    bool ShowDebug { get; set; }

    /// <summary>
    ///     Shows only what this rip worker logged, or everything when null. With everything shown, lines a worker
    ///     logged are prefixed with it (e.g. <c>[W1]</c>) so concurrent rips can be told apart.
    /// </summary>
    int? WorkerFilter { get; set; }

    /// <summary>Renders the most recent entries using the current display options.</summary>
    string GetText();

    void Append(LogEntryModel entry);
    void Clear();
}
