using System.Text;
using NicheImageRipper.Sdk.Interaction;
using QRCoder;

namespace NicheImageRipper.Tui;

/// <summary>Prints manual-action requests (e.g. solving a captcha) and waits for Enter.</summary>
internal sealed class ConsoleUserPrompt : IUserPrompt
{
    public async Task WaitForUserAsync(string message, CancellationToken cancellationToken = default)
    {
        using var prompt = TuiInput.Prompt();
        TuiOutput.Write($"{message} Press Enter to continue...");
        await Task.Run(Console.ReadLine, cancellationToken);
    }

    public async Task<string?> AskForInputAsync(string message, bool isSecret = false,
                                                CancellationToken cancellationToken = default)
    {
        using var prompt = TuiInput.Prompt();
        TuiOutput.Write($"{message} (leave empty to cancel): ", newLine: false);
        Func<string?> read = isSecret ? ReadMasked : Console.ReadLine;
        var input = await Task.Run(read, cancellationToken);
        return string.IsNullOrWhiteSpace(input) ? null : input.Trim();
    }

    public IQrCodePrompt ShowQrCode(string message, string content)
    {
        return new ConsoleQrCodePrompt(message, content);
    }

    private static string? ReadMasked()
    {
        if (Console.IsInputRedirected)
        {
            return Console.ReadLine();
        }

        var input = new StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            switch (key.Key)
            {
                case ConsoleKey.Enter:
                    Console.WriteLine();
                    return input.ToString();
                case ConsoleKey.Backspace when input.Length > 0:
                    input.Length--;
                    Console.Write("\b \b");
                    break;
                default:
                    if (!char.IsControl(key.KeyChar))
                    {
                        input.Append(key.KeyChar);
                        Console.Write('*');
                    }

                    break;
            }
        }
    }
}

/// <summary>
///     Prints the QR code with half-block characters, again each time it's replaced. It can't be closed from the
///     console; stopping the rip cancels whatever is waiting on it.
/// </summary>
internal sealed class ConsoleQrCodePrompt : IQrCodePrompt
{
    private readonly string _message;

    public ConsoleQrCodePrompt(string message, string content)
    {
        _message = message;
        Print(content);
    }

    public CancellationToken Closed => CancellationToken.None;

    public void Update(string content) => Print(content);

    public void Dispose()
    {
    }

    private void Print(string content)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(content, QRCodeGenerator.ECCLevel.M);
        // Inverted, since block characters are drawn in the text colour and most consoles are light on dark
        var qrCode = new AsciiQRCode(data).GetGraphicSmall(drawQuietZones: true, invert: true);
        TuiOutput.Write(_message);
        // Straight to the console: the code is a live login token, so it stays out of the log file
        Console.WriteLine(qrCode);
    }
}
