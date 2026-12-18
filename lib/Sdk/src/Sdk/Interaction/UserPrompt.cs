using Serilog;

namespace NicheImageRipper.Sdk.Interaction;

/// <summary>Lets parsers and download strategies ask the person running the ripper to do something by hand.</summary>
public interface IUserPrompt
{
    /// <summary>
    ///     Shows <paramref name="message"/> (e.g. "solve the captcha in the browser window") and completes once the
    ///     user says they're done.
    /// </summary>
    Task WaitForUserAsync(string message, CancellationToken cancellationToken = default);

    /// <summary>
    ///     Shows <paramref name="message"/> (e.g. "enter the login code") and returns what the user typed, or null if they
    ///     cancelled or this host can't ask anyone.
    /// </summary>
    /// <param name="isSecret">Masks the input, e.g. for a password.</param>
    Task<string?> AskForInputAsync(string message, bool isSecret = false,
                                   CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);

    /// <summary>
    ///     Like <see cref="AskForInputAsync"/>, but for a block of text that can span lines (e.g. a pasted file).
    ///     Hosts without a multi-line input fall back to a single line.
    /// </summary>
    Task<string?> AskForTextAsync(string message, CancellationToken cancellationToken = default) =>
        AskForInputAsync(message, cancellationToken: cancellationToken);

    /// <summary>
    ///     Shows <paramref name="content"/> as a QR code for the user to scan (e.g. to log in), with
    ///     <paramref name="message"/>, until the returned prompt is disposed. Returns immediately; null if this host can't
    ///     show one.
    /// </summary>
    IQrCodePrompt? ShowQrCode(string message, string content) => null;
}

/// <summary>A QR code being shown by <see cref="IUserPrompt.ShowQrCode"/>. Disposing it closes it.</summary>
public interface IQrCodePrompt : IDisposable
{
    /// <summary>Cancelled when the user closes the prompt themselves.</summary>
    CancellationToken Closed { get; }

    /// <summary>Replaces the code, e.g. when a login token expires and a new one is issued.</summary>
    void Update(string content);
}

public static class UserPrompt
{
    /// <summary>
    ///     Set by the host at startup: a dialog in the GUI, a console prompt in the Tui. Defaults to logging the
    ///     request and carrying on, for hosts with nobody to ask (e.g. the Service).
    /// </summary>
    public static IUserPrompt Current { get; set; } = new LoggingUserPrompt();

    private sealed class LoggingUserPrompt : IUserPrompt
    {
        private static readonly ILogger Logger = Log.ForContext<LoggingUserPrompt>();

        public Task WaitForUserAsync(string message, CancellationToken cancellationToken = default)
        {
            Logger.Warning("Manual action needed, but this host can't prompt anyone; continuing without it: {Message}",
                message);
            return Task.CompletedTask;
        }

        public Task<string?> AskForInputAsync(string message, bool isSecret = false,
                                              CancellationToken cancellationToken = default)
        {
            Logger.Warning("Input needed, but this host can't prompt anyone: {Message}", message);
            return Task.FromResult<string?>(null);
        }

        public IQrCodePrompt? ShowQrCode(string message, string content)
        {
            Logger.Warning("A QR code needs scanning, but this host can't show one: {Message}", message);
            return null;
        }
    }
}
