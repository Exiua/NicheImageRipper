namespace NicheImageRipper.Sdk.Utility;

/// <summary>
///     User-Agent values that identify the app itself rather than a browser, for APIs that ask clients to say who they
///     are. Sites that expect a browser use <see cref="Configuration.GeneralConfig.UserAgent"/> instead.
/// </summary>
public static class AppUserAgent
{
    public const string Name = "NicheImageRipper";
    public const string ProjectUrl = "https://github.com/Exiua/NicheImageRipper";

    /// <summary>The app name plus where to find it, for APIs that ask for a contact or project URL.</summary>
    public const string WithContact = $"{Name} (+{ProjectUrl})";
}
