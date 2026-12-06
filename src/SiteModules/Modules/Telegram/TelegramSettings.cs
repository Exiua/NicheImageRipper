using NicheImageRipper.Sdk.Configuration;

namespace NicheImageRipper.SiteModules.Modules.Telegram;

/// <summary>
///     Telegram settings, read from the <c>telegram</c> site config's Custom JSON, e.g.
///     <c>{ "ApiId": "123456", "ApiHash": "0123abcd...", "LoginMethod": "QrCode" }</c>. The account itself is the site
///     config's login: the phone number as the username (not needed for QR code login) and, if the account has
///     two-step verification, its password.
/// </summary>
public class TelegramSettings
{
    [SiteSetting("Login method",
        Description = "How to log in the first time (the session is kept after that): a code Telegram sends to the " +
                      "phone number in the login, or a QR code to scan with the Telegram app (Settings > Devices > " +
                      "Link Desktop Device).")]
    public TelegramLoginMethod LoginMethod { get; set; } = TelegramLoginMethod.Code;

    [SiteSetting("API id", Description = "From https://my.telegram.org/apps")]
    public string ApiId { get; set; } = "";

    [SiteSetting("API hash", Secret = true, Description = "From https://my.telegram.org/apps")]
    public string ApiHash { get; set; } = "";

    [SiteSetting("Skip stickers", Description = "Leave out stickers and custom emoji sent in the chat.")]
    public bool SkipStickers { get; set; } = true;
}

public enum TelegramLoginMethod
{
    /// <summary>Enter the code Telegram sends for the login's phone number.</summary>
    Code,

    /// <summary>Scan a QR code with the Telegram app on a device that's already logged in.</summary>
    QrCode,
}
