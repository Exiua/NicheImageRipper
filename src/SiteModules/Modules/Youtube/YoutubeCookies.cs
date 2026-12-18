using System.Text;
using NicheImageRipper.Sdk.Configuration;
using NicheImageRipper.Sdk.Exceptions;
using NicheImageRipper.Sdk.Interaction;
using NicheImageRipper.Sdk.SiteParsing;
using NicheImageRipper.Sdk.Utility;

namespace NicheImageRipper.SiteModules.Modules.Youtube;

/// <summary>
///     The YouTube cookies yt-dlp uses (<c>yt_cookies.txt</c> in AppData), saved from text the user pastes: a
///     Netscape cookies.txt export (e.g. from a "Get cookies.txt" browser extension) or a <c>Cookie:</c> header
///     copied from the browser's dev tools.
/// </summary>
public static class YoutubeCookies
{
    private const string FileName = "yt_cookies.txt";
    private const string NetscapeHeader = "# Netscape HTTP Cookie File";

    public static string FilePath => AppData.GetPath(FileName);

    public static bool Exists => File.Exists(FilePath);

    public static string GetStatus()
    {
        if (!Exists)
        {
            return "No cookies saved. Age-restricted videos can't be downloaded";
        }

        var count = File.ReadLines(FilePath).Count(IsCookieLine);
        return $"{count} cookies saved {File.GetLastWriteTime(FilePath):yyyy-MM-dd HH:mm}";
    }

    /// <summary>Converts <paramref name="pasted"/> to a Netscape cookies file and saves it, replacing any old one.</summary>
    /// <exception cref="RipperException">The text isn't cookies in a format this understands.</exception>
    public static void Save(string pasted)
    {
        AppData.WriteAllText(FileName, ToNetscape(pasted));
    }

    public static void Delete()
    {
        File.Delete(FilePath);
    }

    /// <exception cref="RipperException">The text isn't cookies in a format this understands.</exception>
    public static string ToNetscape(string pasted)
    {
        var lines = pasted.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines.Length == 0)
        {
            throw new RipperException("No cookies were pasted");
        }

        var cookieLines = lines.Length == 1 && !lines[0].Contains('\t') ? FromHeader(lines[0]) : FromNetscape(lines);
        if (!cookieLines.Any(line => line.Contains("youtube.com", StringComparison.OrdinalIgnoreCase)))
        {
            throw new RipperException("None of the pasted cookies are for youtube.com");
        }

        var file = new StringBuilder();
        file.Append(NetscapeHeader).Append('\n');
        foreach (var line in cookieLines)
        {
            file.Append(line).Append('\n');
        }

        return file.ToString();
    }

    /// <summary>Keeps the cookie lines of a cookies.txt export, repairing ones whose tabs were pasted as spaces.</summary>
    private static List<string> FromNetscape(string[] lines)
    {
        var cookieLines = new List<string>();
        foreach (var line in lines)
        {
            // #HttpOnly_ is a cookie line, not a comment
            if (line.StartsWith('#') && !line.StartsWith("#HttpOnly_", StringComparison.Ordinal))
            {
                continue;
            }

            var fields = line.Split('\t');
            if (fields.Length != 7)
            {
                fields = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            }

            // An empty value leaves 6 fields once tabs have become spaces
            if (fields.Length == 6)
            {
                fields = [..fields, ""];
            }

            if (fields.Length != 7 || !long.TryParse(fields[4], out _))
            {
                throw new RipperException(
                    "That doesn't look like a cookies.txt file or a Cookie header. Each cookies.txt line needs 7 " +
                    $"tab-separated fields: {Truncate(line)}");
            }

            cookieLines.Add(string.Join('\t', fields));
        }

        return cookieLines;
    }

    /// <summary>Turns a <c>Cookie:</c> header's <c>name=value</c> pairs into lines for .youtube.com.</summary>
    private static List<string> FromHeader(string header)
    {
        if (header.StartsWith("cookie:", StringComparison.OrdinalIgnoreCase))
        {
            header = header["cookie:".Length..];
        }

        // The header has no expiry, so give the cookies a year; YouTube's own last about that long
        var expires = DateTimeOffset.UtcNow.AddYears(1).ToUnixTimeSeconds();
        var cookieLines = new List<string>();
        foreach (var pair in header.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var equals = pair.IndexOf('=');
            if (equals <= 0)
            {
                throw new RipperException($"That doesn't look like a Cookie header (expected name=value): {Truncate(pair)}");
            }

            cookieLines.Add(string.Join('\t', ".youtube.com", "TRUE", "/", "TRUE", expires.ToString(),
                pair[..equals].Trim(), pair[(equals + 1)..].Trim()));
        }

        return cookieLines;
    }

    private static bool IsCookieLine(string line) =>
        line.Trim() is { Length: > 0 } trimmed &&
        (!trimmed.StartsWith('#') || trimmed.StartsWith("#HttpOnly_", StringComparison.Ordinal));

    // Cookie values are secrets, so errors only show the start of a line
    private static string Truncate(string text) => text.Length <= 20 ? text : text[..20] + "…";
}

/// <summary>Lets the GUI save and clear the YouTube cookies from the site config editor.</summary>
internal sealed class YoutubeCookiesLoginHandler : ISiteLoginHandler
{
    public string LogInLabel => "Paste cookies";

    public string LogInTip => "Paste YouTube cookies to save them for yt-dlp: a cookies.txt export (e.g. from a " +
                              "\"Get cookies.txt LOCALLY\" browser extension, while on youtube.com) or the Cookie " +
                              "header of a youtube.com request from the browser's dev tools. Replaces any saved cookies";

    public string LogOutLabel => "Clear cookies";

    public string LogOutTip => "Delete the saved YouTube cookies";

    public Task<string> GetStatusAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(YoutubeCookies.GetStatus());

    public async Task<string> LoginAsync(SiteConfig config, CancellationToken cancellationToken = default)
    {
        var pasted = await UserPrompt.Current.AskForTextAsync(
            "Paste your YouTube cookies: a cookies.txt export or a Cookie header from the browser's dev tools.\n" +
            "Logging the browser out of YouTube afterwards ends the session these cookies belong to, so use a " +
            "private window and close it instead.",
            cancellationToken);
        if (pasted is null)
        {
            return YoutubeCookies.GetStatus();
        }

        YoutubeCookies.Save(pasted);
        return YoutubeCookies.GetStatus();
    }

    public Task<string> LogoutAsync(CancellationToken cancellationToken = default)
    {
        YoutubeCookies.Delete();
        return Task.FromResult(YoutubeCookies.GetStatus());
    }
}
