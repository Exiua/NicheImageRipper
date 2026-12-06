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

    public string Input { get; set; } = "";
}
