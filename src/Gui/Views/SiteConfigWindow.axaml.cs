using System;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using NicheImageRipper.Core.FileDownloading;
using NicheImageRipper.Gui.Services.Shared;
using NicheImageRipper.Gui.ViewModels;

namespace NicheImageRipper.Gui.Views;

public partial class SiteConfigWindow : Window
{
    private SiteConfigEditorViewModel ViewModel => (SiteConfigEditorViewModel) DataContext!;

    public SiteConfigWindow()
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

    private async void BrowsePostProcessScript(object? sender, RoutedEventArgs e)
    {
        try
        {
            var site = ViewModel.SelectedSite;
            if (site is null)
            {
                return;
            }

            // The setting is a command line: the program is its first part
            var parts = PostProcessCommand.Parse(site.PostProcessScript);
            var currentDirectory = parts.Count > 0 ? Path.GetDirectoryName(parts[0]) : null;
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = $"Select Post-Process Script for {site.Name}",
                AllowMultiple = false,
                SuggestedStartLocation = string.IsNullOrEmpty(currentDirectory)
                    ? null
                    : await StorageProvider.TryGetFolderFromPathAsync(currentDirectory),
            });
            if (files.Count == 0)
            {
                return;
            }

            var picked = files[0].TryGetLocalPath() ?? Uri.UnescapeDataString(files[0].Path.AbsolutePath);
            // Replace only the program, keeping any arguments already typed
            site.PostProcessScript = PostProcessCommand.Join([picked, ..parts.Skip(1)]);
        }
        catch (Exception exception)
        {
            Console.WriteLine(exception);
        }
    }
}
