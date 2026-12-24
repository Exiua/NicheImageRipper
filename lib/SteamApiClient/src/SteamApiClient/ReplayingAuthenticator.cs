using SteamKit2.Authentication;

namespace SteamApiClient;

/// <summary>
/// Wraps the configured authenticator so that, when a sign-in is resumed after the connection dropped, the Steam Guard
/// code the user already entered is sent again instead of asking them a second time.
/// </summary>
internal sealed class ReplayingAuthenticator(IAuthenticator inner) : IAuthenticator
{
    private readonly Lock _lock = new();
    private string? _lastCode;
    private bool _replayNext;

    /// <summary>Makes the next code request return the last code, unless Steam says that code was wrong.</summary>
    public void ReplayLastCode()
    {
        lock (_lock)
        {
            _replayNext = _lastCode is not null;
        }
    }

    public Task<string> GetDeviceCodeAsync(bool previousCodeWasIncorrect) =>
        GetCodeAsync(previousCodeWasIncorrect, () => inner.GetDeviceCodeAsync(previousCodeWasIncorrect));

    public Task<string> GetEmailCodeAsync(string email, bool previousCodeWasIncorrect) =>
        GetCodeAsync(previousCodeWasIncorrect, () => inner.GetEmailCodeAsync(email, previousCodeWasIncorrect));

    public Task<bool> AcceptDeviceConfirmationAsync() => inner.AcceptDeviceConfirmationAsync();

    private async Task<string> GetCodeAsync(bool previousCodeWasIncorrect, Func<Task<string>> ask)
    {
        lock (_lock)
        {
            var replay = _replayNext && !previousCodeWasIncorrect;
            _replayNext = false;
            if (replay)
            {
                return _lastCode!;
            }
        }

        var code = await ask();
        lock (_lock)
        {
            _lastCode = code;
        }

        return code;
    }
}
