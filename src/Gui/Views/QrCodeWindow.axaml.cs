using System.IO;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using NicheImageRipper.Gui.Services.Shared;
using QRCoder;

namespace NicheImageRipper.Gui.Views;

public partial class QrCodeWindow : Window
{
    public QrCodeWindow()
    {
        InitializeComponent();
        TitleBarTheme.Attach(this);
    }

    public void ShowCode(string message, string content)
    {
        MessageText.Text = message;
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(content, QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(data).GetGraphic(pixelsPerModule: 10, drawQuietZones: false);
        var previous = QrImage.Source as Bitmap;
        QrImage.Source = new Bitmap(new MemoryStream(png));
        previous?.Dispose();
    }

    private void Cancel(object? sender, RoutedEventArgs e)
    {
        Close();
    }
}
