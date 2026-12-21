using System.Security.Cryptography;
using System.Text;
using NicheImageRipper.Core.DataStructures;
using NicheImageRipper.Sdk.Utility;
using Serilog;

namespace NicheImageRipper.Core.FileDownloading;

/// <summary>
///     Where an interrupted rip's resume position (the index to continue from) and rip state (download stats and file
///     hashes) are kept, one pair of files per URL in the data folder, so rips of different URLs never read or clear
///     each other's.
/// </summary>
/// <remarks>
///     Replaces the single <c>.ripIndex</c> and <c>ripState.json</c> in the working directory, which held whichever
///     rip saved last. Those are moved over to their URL the first time the store is used.
/// </remarks>
internal static class RipResumeStore
{
    private const string FolderName = "RipResume";
    private const string PositionExtension = ".index";
    private const string StateExtension = ".state.json";

    private const string LegacyPositionPath = ".ripIndex";
    private const string LegacyStatePath = "ripState.json";

    private static readonly Lock MigrationLock = new();
    private static bool _migrated;

    private static ILogger Logger => Log.ForContext(typeof(RipResumeStore));

    /// <summary>Folder holding the resume files.</summary>
    public static string Directory => AppData.GetPath(FolderName);

    /// <summary>The saved position for <paramref name="url"/>, or null if there isn't one.</summary>
    public static async Task<int?> ReadPositionAsync(string url, CancellationToken cancellationToken = default)
    {
        string contents;
        try
        {
            contents = await File.ReadAllTextAsync(PositionPath(url), cancellationToken);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }

        return ParsePosition(url, contents);
    }

    /// <summary>Whether a resume position is saved for <paramref name="url"/>.</summary>
    public static bool HasPosition(string url)
    {
        try
        {
            return ParsePosition(url, File.ReadAllText(PositionPath(url))) is not null;
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return false;
        }
    }

    public static async Task SavePositionAsync(string url, int index, CancellationToken cancellationToken = default)
    {
        // The URL is kept alongside the index so a file can be told apart from a hash collision, and read by a person
        await File.WriteAllTextAsync(PositionPathForWrite(url), $"{url}|{index}", cancellationToken);
    }

    /// <summary>Moves <paramref name="url"/>'s saved position on by one.</summary>
    /// <returns>False if no position is saved for it.</returns>
    public static async Task<bool> IncrementPositionAsync(string url, CancellationToken cancellationToken = default)
    {
        if (await ReadPositionAsync(url, cancellationToken) is not { } index)
        {
            return false;
        }

        await SavePositionAsync(url, index + 1, cancellationToken);
        return true;
    }

    public static void DeletePosition(string url)
    {
        DeleteIfPresent(PositionPath(url));
    }

    /// <summary>The rip state saved for <paramref name="url"/>, or null if there isn't one.</summary>
    /// <exception cref="System.Text.Json.JsonException">The file exists but couldn't be read.</exception>
    public static RipState? ReadState(string url)
    {
        var path = StatePath(url);
        return File.Exists(path) ? JsonUtility.Deserialize<RipState>(path) : null;
    }

    public static bool HasState(string url)
    {
        return File.Exists(StatePath(url));
    }

    public static void SaveState(string url, RipState state)
    {
        JsonUtility.Serialize(StatePathForWrite(url), state);
    }

    public static void DeleteState(string url)
    {
        DeleteIfPresent(StatePath(url));
    }

    // File.Delete ignores a missing file but not a missing folder, which there is until anything's been saved
    private static void DeleteIfPresent(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (DirectoryNotFoundException)
        {
        }
    }

    /// <summary>Deletes both the position and the state saved for <paramref name="url"/>.</summary>
    public static void Clear(string url)
    {
        DeletePosition(url);
        DeleteState(url);
    }

    /// <summary>Deletes every URL's saved position and state.</summary>
    public static void ClearAll()
    {
        EnsureMigrated();
        try
        {
            System.IO.Directory.Delete(Directory, recursive: true);
        }
        catch (DirectoryNotFoundException)
        {
        }
    }

    private static int? ParsePosition(string url, string contents)
    {
        var separator = contents.LastIndexOf('|');
        if (separator < 0 || contents[..separator] != url ||
            !int.TryParse(contents.AsSpan(separator + 1), out var index))
        {
            return null;
        }

        return index;
    }

    private static string PositionPath(string url) => FilePath(url, PositionExtension);
    private static string StatePath(string url) => FilePath(url, StateExtension);

    private static string PositionPathForWrite(string url)
    {
        System.IO.Directory.CreateDirectory(Directory);
        return PositionPath(url);
    }

    private static string StatePathForWrite(string url)
    {
        System.IO.Directory.CreateDirectory(Directory);
        return StatePath(url);
    }

    private static string FilePath(string url, string extension)
    {
        EnsureMigrated();
        return Path.Combine(Directory, FileKey(url) + extension);
    }

    /// <summary>A filename-safe key for <paramref name="url"/>.</summary>
    internal static string FileKey(string url)
    {
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(url)))[..32];
    }

    /// <summary>
    ///     Moves the legacy single position and state files over to the URL the position names. A legacy state file
    ///     with no position can't be tied to a URL, so it's deleted.
    /// </summary>
    private static void EnsureMigrated()
    {
        if (Volatile.Read(ref _migrated))
        {
            return;
        }

        lock (MigrationLock)
        {
            if (_migrated)
            {
                return;
            }

            // Set first: the moves below build paths through FilePath, which calls back in here
            _migrated = true;
            try
            {
                MigrateLegacyFiles(LegacyPositionPath, LegacyStatePath);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Logger.Warning(e, "Couldn't move the old resume files over; their rip will start from the beginning");
            }
        }
    }

    /// <summary>Moves a legacy position file and state file over to the URL the position names.</summary>
    /// <remarks>Internal so tests can migrate files of their own rather than the working directory's.</remarks>
    internal static void MigrateLegacyFiles(string positionPath, string statePath)
    {
        string? url = null;
        if (File.Exists(positionPath))
        {
            var contents = File.ReadAllText(positionPath);
            var separator = contents.LastIndexOf('|');
            if (separator > 0)
            {
                url = contents[..separator];
                File.Move(positionPath, PositionPathForWrite(url), overwrite: false);
                Logger.Information("Moved the saved resume position of {Url:l} to {Directory}", url, Directory);
            }
            else
            {
                File.Delete(positionPath);
            }
        }

        if (!File.Exists(statePath))
        {
            return;
        }

        if (url is not null)
        {
            File.Move(statePath, StatePathForWrite(url), overwrite: false);
        }
        else
        {
            File.Delete(statePath);
        }
    }
}
