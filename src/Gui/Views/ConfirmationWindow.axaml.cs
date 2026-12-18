using System;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using NicheImageRipper.Gui.Services.Shared;
using NicheImageRipper.Gui.ViewModels;

namespace NicheImageRipper.Gui.Views;

public partial class ConfirmationWindow : Window
{
    private ConfirmationViewModel ViewModel => (ConfirmationViewModel) DataContext!;
    
    private DispatcherTimer? _countdownTimer;

    public ConfirmationWindow()
    {
        InitializeComponent();
        TitleBarTheme.Attach(this);
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        if (!ViewModel.ShowReject)
        {
            Grid.SetColumn(AcceptButton, 2);
        }

        if (ViewModel.ShowInput)
        {
            (ViewModel.MultilineInput ? MultilineInputBox : InputBox).Focus();
        }

        if (ViewModel.AutoAcceptAfter is not { } after)
        {
            return;
        }

        var deadline = DateTime.UtcNow + after;
        UpdateCountdown(deadline);
        _countdownTimer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Normal,
            (_, _) => UpdateCountdown(deadline));
        _countdownTimer.Start();
    }

    protected override void OnClosed(EventArgs e)
    {
        _countdownTimer?.Stop();
        base.OnClosed(e);
    }

    private void UpdateCountdown(DateTime deadline)
    {
        var left = deadline - DateTime.UtcNow;
        if (left <= TimeSpan.Zero)
        {
            _countdownTimer?.Stop();
            ViewModel.Confirmed = true;
            Close(ViewModel);
            return;
        }

        ViewModel.CountdownText = $"{Math.Ceiling(left.TotalSeconds):0} s";
    }

    private void Reject(object? sender, RoutedEventArgs e)
    {
        ViewModel.Confirmed = false;
        Close(ViewModel);
    }
    
    private void Accept(object? sender, RoutedEventArgs e)
    {
        ViewModel.Confirmed = true;
        Close(ViewModel);
    }
}