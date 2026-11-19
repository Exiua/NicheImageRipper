using Avalonia.Controls;
using Avalonia.Interactivity;
using NicheImageRipper.Gui.Services.Shared;
using NicheImageRipper.Gui.ViewModels;

namespace NicheImageRipper.Gui.Views;

public partial class SkipRulesWindow : Window
{
    private SkipRulesEditorViewModel ViewModel => (SkipRulesEditorViewModel) DataContext!;

    public SkipRulesWindow()
    {
        InitializeComponent();
        TitleBarTheme.Attach(this);
    }

    private void Save(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.Validate())
        {
            Close(true);
        }
    }

    private void Cancel(object? sender, RoutedEventArgs e)
    {
        Close(false);
    }
}
