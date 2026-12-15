using NicheImageRipper.Sdk.Configuration;
using NicheImageRipper.Sdk.SiteParsing;

namespace NicheImageRipper.SiteModules.Modules.Telegram;

/// <summary>Lets the GUI log the Telegram account in ahead of a rip, through <see cref="TelegramClientProvider"/>.</summary>
internal sealed class TelegramLoginHandler : ISiteLoginHandler
{
    public Task<string> GetStatusAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(TelegramClientProvider.GetLoginStatus());

    public Task<string> LoginAsync(SiteConfig config, CancellationToken cancellationToken = default) =>
        TelegramClientProvider.LoginAsync(config, cancellationToken);

    public Task<string> LogoutAsync(CancellationToken cancellationToken = default) =>
        TelegramClientProvider.LogoutAsync(cancellationToken);
}
