using System;
using ReactiveUI;

namespace NicheImageRipper.Gui.ViewModels;

public class ConfirmationViewModel : ViewModelBase
{
    public bool Confirmed { get; set; }
    public string Message { get; set; } = "";
    public string AcceptText { get; set; } = "Yes";
    public string RejectText { get; set; } = "No";

    /// <summary>False for a plain "continue" prompt that only needs acknowledging.</summary>
    public bool ShowReject { get; set; } = true;

    /// <summary>Shows a text box for the user to type into (read back from <see cref="Input"/>).</summary>
    public bool ShowInput { get; set; }

    /// <summary>Masks the text box, e.g. for a password.</summary>
    public bool MaskInput { get; set; }

    /// <summary>Makes the text box a tall one that keeps line breaks and tabs, e.g. for a pasted file.</summary>
    public bool MultilineInput { get; set; }

    /// <summary>The single-line text box; <see cref="MultilineInput"/> shows a different one.</summary>
    public bool ShowSingleLineInput => ShowInput && !MultilineInput;

    public bool ShowMultilineInput => ShowInput && MultilineInput;

    public string Input { get; set; } = "";

    /// <summary>Accepts on its own after this long unless the user answers first; the time left is shown.</summary>
    public TimeSpan? AutoAcceptAfter { get; set; }

    /// <summary>The time left before <see cref="AutoAcceptAfter"/> accepts, as text; null without a countdown.</summary>
    public string? CountdownText
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }
}
