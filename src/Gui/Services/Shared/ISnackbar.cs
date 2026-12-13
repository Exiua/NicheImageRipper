using Avalonia.Controls.Notifications;

namespace NicheImageRipper.Gui.Services.Shared;

public interface ISnackbar
{
    public const string DefaultTitle = "Snackbar";

    /// <summary>How long a routine notification stays up.</summary>
    public const long DefaultExpirationMs = 3000;

    /// <summary>For notifications the user may want to act on, such as an available update.</summary>
    public const long ActionableExpirationMs = 8000;

    /// <summary>For errors that stopped ripping and need the user to step in before it can continue.</summary>
    public const long BlockingErrorExpirationMs = 15000;

    public void Show(string message, string title = DefaultTitle, NotificationType type = NotificationType.Information,
                     long expirationMs = DefaultExpirationMs);
}