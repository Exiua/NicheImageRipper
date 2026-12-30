using System.Text;

namespace NicheImageRipper.Core.FileDownloading;

/// <summary>
///     Turns a site's post-process script setting into the program to start and its arguments. The setting is a
///     command line: the program, then its arguments, separated by spaces, with double quotes around any part that
///     contains spaces. <see cref="FolderToken"/> in an argument is replaced with the rip's folder; if no argument has
///     it, the folder is passed as the last argument.
/// </summary>
public static class PostProcessCommand
{
    public const string FolderToken = "$1";

    /// <summary>Builds the program and arguments to run for <paramref name="setting"/> on <paramref name="folderPath"/>.</summary>
    /// <returns>Null if the setting has no program.</returns>
    public static (string Program, IReadOnlyList<string> Arguments)? Build(string? setting, string folderPath)
    {
        var parts = Parse(setting);
        if (parts.Count == 0)
        {
            return null;
        }

        var arguments = parts.Skip(1).ToList();
        if (arguments.Any(a => a.Contains(FolderToken)))
        {
            arguments = arguments.Select(a => a.Replace(FolderToken, folderPath)).ToList();
        }
        else
        {
            arguments.Add(folderPath);
        }

        return (parts[0], arguments);
    }

    /// <summary>Splits <paramref name="setting"/> into the program and its arguments, as written (with tokens left in).</summary>
    public static List<string> Parse(string? setting)
    {
        if (string.IsNullOrWhiteSpace(setting))
        {
            return [];
        }

        var trimmed = setting.Trim();
        // A setting that's just an existing file was written before arguments were supported, and may have
        // unquoted spaces in its path
        return File.Exists(trimmed) ? [trimmed] : Split(trimmed);
    }

    /// <summary>
    ///     Splits on whitespace outside double quotes, and removes the quotes. Backslashes are kept as they are, so
    ///     Windows paths need no escaping. A part can't contain a double quote.
    /// </summary>
    internal static List<string> Split(string commandLine)
    {
        var parts = new List<string>();
        var current = new StringBuilder();
        var inPart = false;
        var inQuotes = false;
        foreach (var c in commandLine)
        {
            if (c == '"')
            {
                inQuotes = !inQuotes;
                inPart = true; // so "" is an empty argument
            }
            else if (char.IsWhiteSpace(c) && !inQuotes)
            {
                if (inPart)
                {
                    parts.Add(current.ToString());
                    current.Clear();
                    inPart = false;
                }
            }
            else
            {
                current.Append(c);
                inPart = true;
            }
        }

        if (inPart)
        {
            parts.Add(current.ToString());
        }

        return parts;
    }

    /// <summary>Writes <paramref name="parts"/> back as a setting, quoting the ones that are empty or contain whitespace.</summary>
    public static string Join(IEnumerable<string> parts)
    {
        return string.Join(' ', parts.Select(p => p.Length == 0 || p.Any(char.IsWhiteSpace) ? $"\"{p}\"" : p));
    }
}
