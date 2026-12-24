using NicheImageRipper.Sdk.Interaction;
using SteamApiClient;
using SteamKit2;
using SteamKit2.Authentication;

namespace NicheImageRipper.SiteModules.Modules.SteamCommunity;

/// <summary>
///     Asks for Steam Guard codes through <see cref="UserPrompt.Current"/>, so the GUI shows a dialog and the Tui a console
///     prompt. SteamKit's console authenticator writes to a console the GUI doesn't have, which left sign-ins waiting
///     on a prompt nobody could see.
/// </summary>
internal sealed class SteamGuardPromptAuthenticator : IAuthenticator
{
    public Task<string> GetDeviceCodeAsync(bool previousCodeWasIncorrect) =>
        AskAsync((previousCodeWasIncorrect ? "That Steam Guard code was incorrect. " : "") +
                 "Enter the Steam Guard code shown in the Steam Mobile app:");

    public Task<string> GetEmailCodeAsync(string email, bool previousCodeWasIncorrect) =>
        AskAsync((previousCodeWasIncorrect ? "That Steam Guard code was incorrect. " : "") +
                 $"Enter the Steam Guard code Steam emailed to {email}:");

    /// <summary>
    ///     Declined so SteamKit falls back to asking for the app's code: approving in the app would leave nothing on
    ///     screen to say the rip is waiting for it.
    /// </summary>
    public Task<bool> AcceptDeviceConfirmationAsync() => Task.FromResult(false);

    private static async Task<string> AskAsync(string message)
    {
        return await UserPrompt.Current.AskForInputAsync(message)
               ?? throw new SteamApiException(
                   "Steam Guard code entry was cancelled. (Hosts that can't prompt, like the Service, need a Steam " +
                   "login done from the GUI or Tui first.)", EResult.Cancelled);
    }
}
