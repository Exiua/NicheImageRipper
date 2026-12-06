using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using NicheImageRipper.Gui.ViewModels;
using NicheImageRipper.Gui.Views;
using NicheImageRipper.Sdk.Interaction;

namespace NicheImageRipper.Gui.Services.Shared;

/// <summary>
///     Shows manual-action requests (e.g. solving a captcha) as a dialog with a single Continue button, and input
///     requests (e.g. a login code) as one with a text box.
/// </summary>
public sealed class GuiUserPrompt : IUserPrompt
{
    public Task WaitForUserAsync(string message, CancellationToken cancellationToken = default)
    {
        return ShowAsync(new ConfirmationViewModel
        {
            Message = message,
            AcceptText = "Continue",
            ShowReject = false,
        }, "Action needed", cancellationToken);
    }

    public async Task<string?> AskForInputAsync(string message, bool isSecret = false,
                                                CancellationToken cancellationToken = default)
    {
        var viewModel = new ConfirmationViewModel
        {
            Message = message,
            AcceptText = "OK",
            RejectText = "Cancel",
            ShowInput = true,
            MaskInput = isSecret,
        };
        await ShowAsync(viewModel, "Input needed", cancellationToken, height: 300);
        return viewModel.Confirmed && !string.IsNullOrWhiteSpace(viewModel.Input) ? viewModel.Input.Trim() : null;
    }

    public IQrCodePrompt ShowQrCode(string message, string content)
    {
        return new GuiQrCodePrompt(message, content);
    }

    private static Task ShowAsync(ConfirmationViewModel viewModel, string title, CancellationToken cancellationToken,
                                  double? height = null)
    {
        return Dispatcher.UIThread.InvokeAsync(async () =>
        {
            var dialog = new ConfirmationWindow
            {
                Title = title,
                DataContext = viewModel,
            };
            if (height is { } h)
            {
                dialog.Height = h;
            }

            await using var registration = cancellationToken.Register(() => Dispatcher.UIThread.Post(dialog.Close));
            var owner = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
            if (owner is not null)
            {
                await dialog.ShowDialog<ConfirmationViewModel?>(owner);
                return;
            }

            var closed = new TaskCompletionSource();
            dialog.Closed += (_, _) => closed.TrySetResult();
            dialog.Show();
            await closed.Task;
        });
    }
}

/// <summary>A non-modal window showing the QR code, opened and updated on the UI thread from any thread.</summary>
internal sealed class GuiQrCodePrompt : IQrCodePrompt
{
    private readonly CancellationTokenSource _closed = new();
    private readonly string _message;
    private QrCodeWindow? _window;
    private bool _disposed;

    public GuiQrCodePrompt(string message, string content)
    {
        _message = message;
        Dispatcher.UIThread.Post(() =>
        {
            if (_disposed)
            {
                return;
            }

            _window = new QrCodeWindow();
            _window.ShowCode(message, content);
            _window.Closed += (_, _) =>
            {
                if (!_disposed)
                {
                    _closed.Cancel();
                }
            };
            var owner = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
            if (owner is not null)
            {
                _window.Show(owner);
            }
            else
            {
                _window.Show();
            }
        });
    }

    public CancellationToken Closed => _closed.Token;

    public void Update(string content)
    {
        Dispatcher.UIThread.Post(() => _window?.ShowCode(_message, content));
    }

    public void Dispose()
    {
        Dispatcher.UIThread.Post(() =>
        {
            _disposed = true;
            _window?.Close();
        });
    }
}
