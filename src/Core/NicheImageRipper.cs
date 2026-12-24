using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using NicheImageRipper.Core.Cache;
using NicheImageRipper.Core.DataStructures;
using NicheImageRipper.Core.Enums;
using NicheImageRipper.Core.ExtensionMethods;
using NicheImageRipper.Core.FileDownloading;
using NicheImageRipper.Core.History;
using NicheImageRipper.Core.SiteParsing;
using NicheImageRipper.Sdk.Common.ExtensionMethods;
using NicheImageRipper.Sdk.Configuration;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.Exceptions;
using NicheImageRipper.Sdk.Features;
using NicheImageRipper.Sdk.FileDownloading;
using NicheImageRipper.Sdk.Managers;
using NicheImageRipper.Sdk.SiteParsing;
using NicheImageRipper.Sdk.Utility;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using File = System.IO.File;
using UrlUtility = NicheImageRipper.Core.Utility.UrlUtility;

namespace NicheImageRipper.Core;

public partial class NicheImageRipper : IDisposable
{
    public static string Title => "NicheImageRipper";
    public static GeneralConfig Config => Sdk.Configuration.Config.Instance;
    public static FlareSolverrManager FlareSolverrManager => FlareSolverrManager.Instance;
    public static Version Version { get; } = AssemblyVersionUtility.Of(typeof(NicheImageRipper).Assembly);

    public static IAvailableFeatures AvailableFeatures { get; } = AvailableFeatureManager.AvailableFeatures;

    protected ILogger Logger { get; } = Log.ForContext<NicheImageRipper>();

    public List<string> UrlQueue { get; set; } = [];

    // Guards UrlQueue against the rip loop and UI/service threads modifying it at the same time
    private readonly Lock _urlQueueLock = new();

    /// <summary>Thread-safe copy of the queue, for displaying while a rip is running.</summary>
    public List<string> GetUrlQueueSnapshot()
    {
        lock (_urlQueueLock)
        {
            return [..UrlQueue];
        }
    }
    private bool IsQueued(string url)
    {
        lock (_urlQueueLock)
        {
            return UrlQueue.Contains(url);
        }
    }

    private int UrlQueueCount
    {
        get
        {
            lock (_urlQueueLock)
            {
                return UrlQueue.Count;
            }
        }
    }

    public event Action? OnUrlQueueUpdated;

    /// <summary>What to do with a queued URL that's already in the rip history.</summary>
    public static ReRipBehavior ReRipBehavior
    {
        get => Config.ReRipBehavior;
        set => Config.ReRipBehavior = value;
    }

    /// <summary>What re-ripping an updatable gallery downloads, unless the site overrides it.</summary>
    public static GalleryUpdateMode GalleryUpdateMode
    {
        get => Config.GalleryUpdateMode;
        set => Config.GalleryUpdateMode = value;
    }

    /// <summary>Which site overrides a parser uses when another parser delegates to it.</summary>
    public static SubParserOverrideMode SubParserOverrides
    {
        get => Config.SubParserOverrides;
        set => Config.SubParserOverrides = value;
    }

    /// <summary>What the front end does once ripping empties the queue.</summary>
    public static QueueCompletionAction QueueCompletionAction
    {
        get => Config.QueueCompletionAction;
        set => Config.QueueCompletionAction = value;
    }

    public static bool SkipFailedDownloads
    {
        get => Config.SkipFailedDownloads;
        set => Config.SkipFailedDownloads = value;
    }

    public static FilenameScheme FilenameScheme
    {
        get => Config.FilenameScheme;
        set => Config.FilenameScheme = value;
    }

    public static UnzipProtocol UnzipProtocol
    {
        get => Config.UnzipProtocol;
        set => Config.UnzipProtocol = value;
    }

    public static PostDownloadAction PostDownloadAction
    {
        get => Config.PostDownloadAction;
        set => Config.PostDownloadAction = value;
    }

    public static string SavePath
    {
        get => Config.SavePath;
        set => Config.SavePath = value;
    }

    public static int MaxRetries
    {
        get => Config.MaxRetries;
        set => Config.MaxRetries = value;
    }

    public static int RetryDelay
    {
        get => Config.RetryDelay;
        set => Config.RetryDelay = value;
    }

    public static bool SaveUnfinishedUrls
    {
        get => Config.SaveUnfinishedUrls;
        set => Config.SaveUnfinishedUrls = value;
    }

    protected static HistoryManager HistoryDb => HistoryManager.Instance;

    protected bool Debugging { get; set; }

    private CancellationTokenSource _cancellationTokenSource = new();
    private Exception? _lastException;
    private bool _disposed;

    static NicheImageRipper()
    {
        Console.OutputEncoding = Encoding.UTF8;
        Console.InputEncoding = Encoding.UTF8;
    }

    public NicheImageRipper()
    {
        // Here rather than in the static constructor: the thin GUI reads statics (e.g. Version) but rips nothing
        // locally, so it must not look for or download ffmpeg
        FfmpegProvider.EnsureInBackground();
    }

    public void LoadUrls(List<string> loadedUrls)
    {
        foreach (var url in loadedUrls)
        {
            AddToUrlQueue(url, noCheck: true);
        }

        OnUrlQueueUpdated?.Invoke();
    }
    
    /// <summary>
    ///     Loads URLs from a saved URL list (see <see cref="Utility.UrlListFile"/>). If the file is one of the unfinished-rip
    ///     snapshots in <see cref="UnfinishedUrlsDirectory"/>, future saves are bound to it, so it gets updated in
    ///     place as URLs finish and deleted once the queue empties. Any other file is only read: binding it would
    ///     mean overwriting and eventually deleting a file the user picked from elsewhere.
    /// </summary>
    /// <exception cref="InvalidDataException">The file isn't a valid URL list.</exception>
    public void LoadUrlsFromFile(string path)
    {
        if (!Utility.UrlListFile.TryRead(path, out var loadedUrls, out var error))
        {
            throw new InvalidDataException($"{path}: {error}");
        }

        LoadUrls(loadedUrls);
        if (IsUnfinishedUrlsSnapshot(path))
        {
            _unfinishedUrlsPath = path;
        }
    }

    private static bool IsUnfinishedUrlsSnapshot(string path)
    {
        var directory = Path.GetFullPath(UnfinishedUrlsDirectory) + Path.DirectorySeparatorChar;
        return Path.GetFullPath(path).StartsWith(directory, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Queues the history URL of every folder in <see cref="SavePath"/> that holds no files (subfolders included),
    ///     so rips whose files were lost or never downloaded are done again. Each one's resume position and gallery
    ///     update state are cleared first, so the rip downloads everything instead of resuming or fetching only new
    ///     items. Folders with no history entry, and URLs already queued or being ripped, are skipped.
    /// </summary>
    /// <returns>The URLs that were queued.</returns>
    public List<string> QueueUrlsFromEmptyDirectories()
    {
        var queued = new List<string>();
        if (!Directory.Exists(SavePath))
        {
            return queued;
        }

        var active = ActiveUrls.ToHashSet();
        foreach (var dir in Directory.EnumerateDirectories(SavePath, "*", SearchOption.TopDirectoryOnly))
        {
            try
            {
                if (Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Any())
                {
                    continue;
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Logger.Warning(e, "Couldn't check whether {Path} is empty", dir);
                continue;
            }

            var historyEntry = HistoryDb.GetHistoryEntryByDirectoryName(Path.GetFileName(dir));
            if (historyEntry is null)
            {
                continue;
            }

            var url = NormalizeUrl(historyEntry.Url);
            if (active.Contains(url) || IsQueued(url) || queued.Contains(url))
            {
                continue;
            }

            FileRipper.ClearSavedState(url);
            GalleryUpdates.GalleryStateManager.Instance.RemoveState(url);
            AddToUrlQueue(url, noCheck: true);
            queued.Add(url);
        }

        Logger.Information("Queued {Count} URL(s) from empty folders in {Path}", queued.Count, SavePath);
        if (queued.Count > 0)
        {
            OnUrlQueueUpdated?.Invoke();
        }

        return queued;
    }

    public static List<HistoryEntry> GetHistoryPage(int start, int offset, HistoryFilter? filter = null)
    {
        return HistoryDb.GetHistory(start, offset, filter);
    }

    public static int GetHistoryCount()
    {
        return HistoryDb.GetHistoryEntryCount();
    }

    // FIXME: Error handling is not implemented
    private List<RejectedUrlInfo> QueueUrlsHelper(string urls)
    {
        var urlList = SeparateString(urls, "https://");
        var failedUrls = new List<RejectedUrlInfo>();
        foreach (var (i, url) in urlList.Enumerate())
        {
            var normalizedUrl = NormalizeUrl(url);
            if (normalizedUrl.Contains("http://"))
            {
                var urlsSplit = SeparateString(normalizedUrl, "http://");
                failedUrls.AddRange(urlsSplit.Select(u => AddToUrlQueue(NormalizeUrl(u), i))
                                             .OfType<RejectedUrlInfo>());
            }
            else
            {
                Logger.Debug("Checking URL: {Url}", normalizedUrl);
                if (UrlUtility.UrlCheck(normalizedUrl))
                {
                    if (!IsQueued(normalizedUrl))
                    {
                        var result = AddToUrlQueue(normalizedUrl, i);
                        failedUrls.AddIfNotNull(result);
                    }
                    else
                    {
                        failedUrls.Add(new RejectedUrlInfo(normalizedUrl, QueueFailureReason.AlreadyQueued));
                    }
                }
                else
                {
                    failedUrls.Add(new RejectedUrlInfo(normalizedUrl, QueueFailureReason.NotSupported));
                }
            }
        }

        return failedUrls;
    }
    
    public static string NormalizeUrl(string url)
    {
        var host = new Uri(url).Host;

        foreach (var (pattern, kind, normalize) in HtmlParserFactory.UrlNormalizers)
        {
            var matches = kind switch
            {
                UrlMatchKind.StartsWith => host.StartsWith(pattern, StringComparison.OrdinalIgnoreCase),
                UrlMatchKind.Contains => host.Contains(pattern, StringComparison.OrdinalIgnoreCase),
                UrlMatchKind.EndsWith => host.EndsWith(pattern, StringComparison.OrdinalIgnoreCase),
                _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
            };

            if (matches)
            {
                return normalize(url);
            }
        }

        return url.Split("?")[0];
    }

    /// <summary>
    ///     Clears everything saved from previous rips of <paramref name="url"/>: its resume position, rip state,
    ///     partial save, gallery update state, cached links and its site's parser cache. Its download folder is left
    ///     for the ripper's <see cref="FileRipper.CleanStartUrl"/> to delete once it knows the folder's name.
    /// </summary>
    private void ClearPreviousRip(string url)
    {
        Logger.Information("Clearing everything saved from previous rips of {Url:l} for a clean start", url);
        FileRipper.ClearSavedState(url);
        PartialSaves.PartialSaveManager.Instance.RemovePartialSave(url);
        GalleryUpdates.GalleryStateManager.Instance.RemoveState(url);
        Sdk.Managers.TimeSensitiveParserStateManager.Instance.RemoveLinks(url);
        if (ResolveParserType(url) is { } parserType)
        {
            CacheClearing.ClearFor(parserType);
        }
    }

    public static List<string> GetSupportedSites()
    {
        var supportedUrls = HtmlParserFactory.SupportedUrls.ToList();
        return supportedUrls;
    }

    public static List<string> GetParserNames()
    {
        return HtmlParserFactory.ParserNames.Order(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>The update strategies of every updatable parser, keyed by parser name.</summary>
    public static Dictionary<string, GalleryUpdateSupport> GetGalleryUpdateSupport()
    {
        var supportByName = new Dictionary<string, GalleryUpdateSupport>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in HtmlParserFactory.ParserNames)
        {
            if (GalleryUpdateSupport.For(HtmlParserFactory.ResolveType(name)) is { } support)
            {
                supportByName[name] = support;
            }
        }

        return supportByName;
    }

    /// <summary>The custom settings schema of every parser that declares one, keyed by parser name.</summary>
    public static Dictionary<string, SiteSettingsSchema> GetSiteSettingsSchemas()
    {
        var schemaByName = new Dictionary<string, SiteSettingsSchema>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in HtmlParserFactory.ParserNames)
        {
            if (SiteSettingsSchema.For(HtmlParserFactory.ResolveType(name)) is { } schema)
            {
                schemaByName[name] = schema;
            }
        }

        return schemaByName;
    }

    /// <summary>Folder (relative to the working directory) holding one JSON URL list per unfinished rip.</summary>
    public static string UnfinishedUrlsDirectory => AppData.GetPath("UnfinishedRips");
    private static string LegacyUnfinishedUrlsFile => AppData.GetPath("UnfinishedRips.json");

    private string? _unfinishedUrlsPath;

    /// <summary>Suffix for URL lists set aside with <see cref="SaveQueueToFileAndClear"/>.</summary>
    public const string SavedQueueFileSuffix = ".saved.json";

    /// <summary>
    ///     Sets the current queue aside: writes it to a new file in <see cref="UnfinishedUrlsDirectory"/>, empties
    ///     the queue, and unbinds the session's unfinished-URLs file so the next queue starts a new one. A URL that's
    ///     mid-rip finishes, and is also in the saved file in case it doesn't.
    /// </summary>
    /// <returns>Path of the saved file, or null if the queue was empty</returns>
    public string? SaveQueueToFileAndClear()
    {
        List<string> urls;
        lock (_urlQueueLock)
        {
            urls = [..UrlQueue];
            UrlQueue.Clear();
        }

        if (urls.Count == 0)
        {
            return null;
        }

        Directory.CreateDirectory(UnfinishedUrlsDirectory);
        var path = Path.Combine(UnfinishedUrlsDirectory, $"{Guid.NewGuid():N}{SavedQueueFileSuffix}");
        try
        {
            JsonUtility.Serialize(path, urls);
        }
        catch
        {
            // Don't lose the queue if the file couldn't be written
            lock (_urlQueueLock)
            {
                UrlQueue.InsertRange(0, urls);
            }

            throw;
        }

        // The session's own snapshot holds (at most) these same URLs, so the saved file supersedes it
        lock (_unfinishedUrlsLock)
        {
            if (_unfinishedUrlsPath is not null)
            {
                FileUtility.SilentlyRemoveFile(_unfinishedUrlsPath);
                _unfinishedUrlsPath = null;
            }
        }

        Logger.Information("Saved {Count} queued URL(s) to {Path} and cleared the queue", urls.Count, path);
        OnUrlQueueUpdated?.Invoke();
        return path;
    }

    private void SaveUnfinishedUrlsToDisk()
    {
        if (!SaveUnfinishedUrls)
        {
            return;
        }

        // Concurrent rips each save after finishing a URL, so only one writes the file at a time
        lock (_unfinishedUrlsLock)
        {
            var urls = GetUrlQueueSnapshot();
            if (urls.Count == 0)
            {
                if (_unfinishedUrlsPath is not null)
                {
                    FileUtility.SilentlyRemoveFile(_unfinishedUrlsPath);
                    _unfinishedUrlsPath = null;
                }

                return;
            }

            _unfinishedUrlsPath ??= ResolveUnfinishedUrlsPath();
            JsonUtility.Serialize(_unfinishedUrlsPath, urls);
        }
    }

    private readonly Lock _unfinishedUrlsLock = new();

    /// <summary>
    ///     Picks which unfinished-URLs snapshot file this run should write to. If an existing saved
    ///     list's contents are a superset of the current queue (i.e., the current queue looks like the
    ///     remainder of that saved run), that file is reused and updated in place as URLs finish. If no
    ///     existing saved list matches, a new file is created, so an unrelated batch of URLs doesn't
    ///     overwrite previously-saved unfinished work from a different session.
    /// </summary>
    private string ResolveUnfinishedUrlsPath()
    {
        Directory.CreateDirectory(UnfinishedUrlsDirectory);
        MigrateLegacyUnfinishedUrlsFile();

        var currentUrls = GetUrlQueueSnapshot().ToHashSet();
        foreach (var candidatePath in Directory.EnumerateFiles(UnfinishedUrlsDirectory, "*.json"))
        {
            // Lists set aside on purpose are only resumed by loading them explicitly; adopting one here would
            // rewrite it down to whatever unrelated queue happens to be a subset of it
            if (candidatePath.EndsWith(SavedQueueFileSuffix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            List<string>? savedUrls;
            try
            {
                savedUrls = JsonUtility.Deserialize<List<string>>(candidatePath);
            }
            catch (JsonException)
            {
                continue; // Ignore unreadable/corrupt snapshot files
            }

            if (savedUrls is not null && currentUrls.IsSubsetOf(savedUrls))
            {
                Logger.Debug("Resuming unfinished URL list {Path}", candidatePath);
                return candidatePath;
            }
        }

        var newPath = Path.Combine(UnfinishedUrlsDirectory, $"{Guid.NewGuid():N}.json");
        Logger.Debug("Starting new unfinished URL list {Path}", newPath);
        return newPath;
    }

    private static void MigrateLegacyUnfinishedUrlsFile()
    {
        if (!File.Exists(LegacyUnfinishedUrlsFile))
        {
            return;
        }

        try
        {
            var destination = Path.Combine(UnfinishedUrlsDirectory, $"{Guid.NewGuid():N}.json");
            File.Move(LegacyUnfinishedUrlsFile, destination);
        }
        catch (IOException)
        {
            // Best-effort; leave the legacy file in place if it's locked or otherwise unmovable.
        }
    }

    /// <summary>
    ///     Moves the saved resume position of <paramref name="url"/> on by one, so the next rip of it skips the entry
    ///     it stopped at. Defaults to the URL being ripped, then the last rip, then the head of the queue.
    /// </summary>
    /// <returns>False if no position is saved for that URL.</returns>
    public Task<bool> SkipEntry(string? url = null, CancellationToken cancellationToken = default)
    {
        url ??= CurrentUrl ?? NullIfEmpty(GetCurrentRipFiles().Url) ?? GetUrlQueueSnapshot().FirstOrDefault();
        return url is null ? Task.FromResult(false) : FileRipper.IncrementSavedRipPosition(url, cancellationToken);

        static string? NullIfEmpty(string? value) => string.IsNullOrEmpty(value) ? null : value;
    }

    public static void ClearCache()
    {
        CacheClearing.ClearAll();
    }

    /// <summary>
    ///     Splits a string while keeping the delimiter attached to each part
    /// </summary>
    /// <param name="baseString">String to split</param>
    /// <param name="delimiter">Delimiter to split the string by</param>
    /// <returns>List of split element from the baseString with delimiters still attached</returns>
    private static IEnumerable<string> SeparateString(string baseString, string delimiter)
    {
        var stringList = baseString.Split(delimiter); // Split by delimiter
        if (stringList[0] == "")
        {
            stringList = stringList[1..];
        }

        return stringList.Select(s => delimiter + s.Trim());
    }

    private static readonly Version UnknownVersion = new(0, 0, 0);
    private const string LatestReleaseUrl = "https://api.github.com/repos/Exiua/NicheImageRipper/releases/latest";
    private static readonly TimeSpan UpdateCheckTimeout = TimeSpan.FromSeconds(15);
    private Version? _latestVersion;

    /// <summary>
    ///     Gets the latest released version of the NicheImageRipper. Only successful lookups are cached, so a failed check
    ///     (e.g. no network) is retried next time.
    /// </summary>
    /// <returns>Latest version, or null if it couldn't be retrieved</returns>
    public async Task<Version?> GetLatestVersionAsync(CancellationToken cancellationToken = default)
    {
        if (_latestVersion is null)
        {
            var latestVersion = await GetLatestVersion(cancellationToken);
            if (latestVersion != UnknownVersion)
            {
                _latestVersion = latestVersion;
            }
        }

        return _latestVersion;
    }

    /// <summary>
    ///     Checks if the current version is the latest version
    /// </summary>
    /// <returns>true if up to date, false if a newer release exists, null if the latest version couldn't be retrieved</returns>
    public async Task<bool?> IsLatestVersion(CancellationToken cancellationToken = default)
    {
        var latestVersion = await GetLatestVersionAsync(cancellationToken);
        return latestVersion is null ? null : Version >= latestVersion;
    }

    /// <summary>
    ///     Retrieves the latest version of the NicheImageRipper from the remote git repo
    /// </summary>
    /// <returns>Latest version of the NicheImageRipper or 0.0.0 if unable to connect to the repo</returns>
    private static async Task<Version> GetLatestVersion(CancellationToken cancellationToken = default)
    {
        using var client = new HttpClient();
        client.Timeout = UpdateCheckTimeout;
        // GitHub's API asks clients to identify themselves rather than pose as a browser
        client.DefaultRequestHeaders.Add(RequestHeaderKeys.UserAgent, AppUserAgent.WithContact);
        try
        {
            var response = await client.GetAsync(LatestReleaseUrl, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return UnknownVersion;
            }

            var jsonString = await response.Content.ReadAsStringAsync(cancellationToken);
            var release = JsonSerializer.Deserialize<GitHubRelease>(jsonString);
            // Tags are formatted as "v5.0.0"
            var versionString = release?.TagName?.TrimStart('v', 'V');
            return Version.TryParse(versionString, out var version) ? version : UnknownVersion;
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or InvalidOperationException
                                      || (e is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            Log.Warning(e, "Failed to retrieve the latest version");
            return UnknownVersion;
        }
    }

    protected static void NormalizeUrlsInDb()
    {
        const int batchSize = 1000;

        var numEntries = HistoryDb.GetHistoryEntryCount();
        var transaction = HistoryDb.BeginTransaction();
        try
        {
            for (var i = 1; i < numEntries; i++)
            {
                var url = HistoryDb.GetUrlById(i, transaction);
                if (url is null)
                {
                    throw new RipperException("Failed to retrieve URL from database for ID: " + i);
                }

                var normalizedUrl = NormalizeUrl(url);
                if (url != normalizedUrl)
                {
                    HistoryDb.UpdateHistoryEntryUrlById(i, normalizedUrl, transaction);
                }

                if (i % batchSize == 0)
                {
                    transaction.Commit();
                    transaction.Dispose();
                    transaction = HistoryDb.BeginTransaction();
                }
            }

            // Commit any remaining entries
            if (numEntries % batchSize != 0)
            {
                transaction.Commit();
            }
        }
        catch
        {
            transaction.Rollback();
            throw;
        }
        finally
        {
            transaction.Dispose();
        }
    }

    protected virtual RejectedUrlInfo? AddToUrlQueue(string url, int index = -1, bool noCheck = false)
    {
        var normalizedUrl = NormalizeUrl(url);
        if (!noCheck)
        {
            // Parsers' URL normalizers (INormalizingHtmlParser) give every variant of a URL one canonical form,
            // which is also the form history stores, so it can be looked up directly
            if (HistoryDb.GetHistoryByUrl(normalizedUrl) is not null)
            {
                return new RejectedUrlInfo(normalizedUrl, QueueFailureReason.PreviouslyProcessed, index);
            }
        }

        lock (_urlQueueLock)
        {
            UrlQueue.Add(normalizedUrl);
        }

        SignalQueueChanged();
        return null;
    }

    private static readonly Lazy<IReadOnlyList<IQueueInputExpander>> InputExpanders =
        new(() => Utility.ReflectionDiscovery.DiscoverImplementations<IQueueInputExpander>());

    /// <summary>Applies the first site module expander that recognises the input (e.g. <c>booru tag1 tag2</c>).</summary>
    private static string ExpandInput(string userInput)
    {
        var trimmed = userInput.Trim();
        foreach (var expander in InputExpanders.Value)
        {
            if (expander.TryExpand(trimmed) is { } urls)
            {
                return string.Join(" ", urls);
            }
        }

        return userInput;
    }

    public RejectedUrlsInfo QueueUrls(string userInput)
    {
        userInput = ExpandInput(userInput);
        var currentCount = UrlQueueCount;
        var rejectedUrls = new RejectedUrlsInfo(currentCount);
        var failedUrls = QueueUrlsHelper(userInput);
        if (currentCount != UrlQueueCount)
        {
            OnUrlQueueUpdated?.Invoke();
        }

        return rejectedUrls.WithRejectedUrls(failedUrls);
    }

    public void ForceQueueUrls(string url)
    {
        var normalizedUrl = NormalizeUrl(url);
        bool added;
        lock (_urlQueueLock)
        {
            added = !UrlQueue.Contains(normalizedUrl);
            if (added)
            {
                UrlQueue.Add(normalizedUrl);
            }
        }

        if (added)
        {
            SignalQueueChanged();
            OnUrlQueueUpdated?.Invoke();
        }
        else
        {
            Logger.Warning("URL {Url} is already in the queue.", normalizedUrl);
        }
    }

    public void RequeueUrls(RejectedUrlsInfo rejectedUrlsInfo)
    {
        var urls = rejectedUrlsInfo.Urls;
        var startIndex = rejectedUrlsInfo.StartIndex;
        if (urls.Count == 0)
        {
            return;
        }

        Logger.Debug("Re-queuing {Count} URLs", urls.Count);
        lock (_urlQueueLock)
        {
            var offset = 0;
            foreach (var url in urls)
            {
                // The queue may have shrunk while the user was confirming re-rips, so clamp the insert position
                UrlQueue.Insert(Math.Min(startIndex + offset, UrlQueue.Count), url.Url);
                offset++;
            }
        }

        SignalQueueChanged();
        OnUrlQueueUpdated?.Invoke();
    }

    public void DequeueUrls(IEnumerable<string> urlsToRemove)
    {
        var toRemove = urlsToRemove.ToHashSet();
        int removed;
        lock (_urlQueueLock)
        {
            // Modify in place rather than replacing the list, which the rip loop may be reading
            removed = UrlQueue.RemoveAll(toRemove.Contains);
        }

        DismissFailedRips(toRemove);
        if (removed > 0)
        {
            OnUrlQueueUpdated?.Invoke();
        }
    }

    public virtual void UpdateHistory(RipInfo ripInfo, string url)
    {
        // Held across the check and the insert, so two rips ending at once can't both add the same folder
        lock (HistoryUpdateLock)
        {
            var duplicate = HistoryDb.GetHistoryEntryByDirectoryName(ripInfo.DirectoryName);
            if (duplicate is not null)
            {
                Logger.Debug("Duplicate found: {Url}; Updating...", url);
                // The folder may have been ripped from a different URL before, so update the entry that was found
                HistoryDb.UpdateDateByUrl(duplicate.Url, DateTime.Now);
            }
            else
            {
                Logger.Debug("Adding to history: {Url}", url);
                var entry = new HistoryEntry(ripInfo.DirectoryName, url, ripInfo.NumUrls);
                HistoryDb.InsertHistoryRecord(entry);
            }
        }
    }

    private static readonly Lock HistoryUpdateLock = new();

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        DisposeRippers();
        GC.SuppressFinalize(this);
    }

    ~NicheImageRipper()
    {
        Dispose();
    }

    private class GitHubRelease
    {
        [JsonPropertyName("tag_name")]
        public string? TagName { get; set; }
    }
}