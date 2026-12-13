using System;
using Avalonia.Controls.Notifications;

namespace NicheImageRipper.Gui.Services.Shared;

public class Snackbar(WindowNotificationManager manager) : ISnackbar
{
    public void Show(string message, string title = ISnackbar.DefaultTitle, NotificationType type = NotificationType.Information, long expirationMs = ISnackbar.DefaultExpirationMs)
    {
        manager.Show(new Notification(
            title,
            message,
            NotificationType.Information,
            TimeSpan.FromMilliseconds(expirationMs)
        ));
    }
}