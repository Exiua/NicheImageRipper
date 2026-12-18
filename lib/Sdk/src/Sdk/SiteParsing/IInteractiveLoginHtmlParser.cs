using System.Reflection;
using NicheImageRipper.Sdk.Configuration;

namespace NicheImageRipper.Sdk.SiteParsing;

/// <summary>
///     Implemented by parsers whose login needs the user (a code, a QR code scan, ...) and is kept between runs, so it
///     can be done ahead of a rip. The GUI's site config editor shows the <see cref="LoginHandler"/>'s status with log
///     in and log out buttons.
/// </summary>
public interface IInteractiveLoginHtmlParser
{
    static abstract ISiteLoginHandler LoginHandler { get; }

    /// <summary>The login handler of <paramref name="parserType"/>, or null if it doesn't have one.</summary>
    static ISiteLoginHandler? For(Type? parserType)
    {
        if (parserType is null || !typeof(IInteractiveLoginHtmlParser).IsAssignableFrom(parserType))
        {
            return null;
        }

        // FlattenHierarchy: the member may be declared on a shared base parser
        return (ISiteLoginHandler?)parserType.GetProperty(nameof(LoginHandler),
                                                 BindingFlags.Public | BindingFlags.Static |
                                                 BindingFlags.FlattenHierarchy)
                                             ?.GetValue(null);
    }
}

/// <summary>Logs a site's account in and out, prompting the user through <see cref="Interaction.UserPrompt"/>.</summary>
public interface ISiteLoginHandler
{
    /// <summary>A short description of the login, e.g. "Logged in as ..." or "Not logged in". Doesn't prompt.</summary>
    Task<string> GetStatusAsync(CancellationToken cancellationToken = default);

    /// <summary>
    ///     Logs in with <paramref name="config"/> (which may not be saved yet), replacing any current login, and returns
    ///     the new status.
    /// </summary>
    /// <exception cref="Exceptions.RipperException">The login failed or was cancelled; the message says why.</exception>
    Task<string> LoginAsync(SiteConfig config, CancellationToken cancellationToken = default);

    /// <summary>Ends the current login, if any, so the next one starts over. Returns the new status.</summary>
    Task<string> LogoutAsync(CancellationToken cancellationToken = default);

    /// <summary>The GUI's label for <see cref="LoginAsync"/>'s button.</summary>
    string LogInLabel => "Log in";

    /// <summary>The GUI's tooltip for <see cref="LoginAsync"/>'s button.</summary>
    string LogInTip => "Log in now with the values below (they don't need saving first), instead of being asked " +
                       "during a rip. A saved session that still works is reused";

    /// <summary>The GUI's label for <see cref="LogoutAsync"/>'s button.</summary>
    string LogOutLabel => "Log out";

    /// <summary>The GUI's tooltip for <see cref="LogoutAsync"/>'s button.</summary>
    string LogOutTip => "End the saved session, so the next login starts over (e.g. to switch accounts)";
}
