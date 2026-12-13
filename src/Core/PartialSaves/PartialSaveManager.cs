using System.Data;
using System.Data.SQLite;
using Dapper;
using NicheImageRipper.Sdk.Cache;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.SiteParsing;
using NicheImageRipper.Sdk.Utility;
using Serilog;

namespace NicheImageRipper.Core.PartialSaves;

public class PartialSaveManager : ICacheOwner
{
    private const int MaxSaves = 10;

    private static readonly string ConnectionString = new SQLiteConnectionStringBuilder
    {
        DataSource = AppData.GetPathForWrite(AppData.DatabaseFileName),
        ForeignKeys = true,
    }.ToString();

    private static readonly ILogger Logger = Log.ForContext<PartialSaveManager>();

    public static PartialSaveManager Instance { get; } = new();

    private readonly SQLiteConnection _connection = new(ConnectionString);

    private readonly Lock _databaseLock = new();

    // URLs being ripped, with how many rips of each, whose saves aren't evicted to make room. Guarded by _databaseLock
    private readonly Dictionary<string, int> _inUse = [];

    private PartialSaveManager()
    {
        Initialize();
    }

    /// <summary>
    ///     Keeps <paramref name="url"/>'s save from being evicted to make room for other saves until the returned
    ///     handle is disposed. Held by a rip for as long as it runs, so concurrent rips can't evict each other's links.
    /// </summary>
    public IDisposable MarkInUse(string url)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(url);
        lock (_databaseLock)
        {
            _inUse[url] = _inUse.GetValueOrDefault(url) + 1;
        }

        return new InUseHandle(this, url);
    }

    private void ReleaseInUse(string url)
    {
        lock (_databaseLock)
        {
            if (_inUse.TryGetValue(url, out var count) && count > 1)
            {
                _inUse[url] = count - 1;
            }
            else
            {
                _inUse.Remove(url);
            }
        }
    }

    private sealed class InUseHandle(PartialSaveManager owner, string url) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                owner.ReleaseInUse(url);
            }
        }
    }

    private void Initialize()
    {
        _connection.Open();

        const string createMainTableQuery = """
                                            CREATE TABLE IF NOT EXISTS partial_saves (
                                                -- Partial Save Metadata
                                                id INTEGER PRIMARY KEY AUTOINCREMENT,
                                                Url TEXT NOT NULL,
                                                LastUsed DATETIME NOT NULL,
                                                -- PartialSaveEntry data
                                                Cookies TEXT NOT NULL,
                                                Referer TEXT NOT NULL,
                                                FilenameScheme INTEGER NOT NULL,
                                                DownloadMode INTEGER NOT NULL,
                                                NumUrls INTEGER NOT NULL,
                                                DirectoryName TEXT NOT NULL,
                                                MaxConcurrentDownloads INTEGER
                                            );
                                            """;
        const string createIndexQuery = "CREATE INDEX IF NOT EXISTS url_index ON partial_saves (Url);";

        // Subtable corresponds to the List<ImageLink> Urls property of PartialSaveEntry
        const string createSubTableQuery = """
                                           CREATE TABLE IF NOT EXISTS partial_save_urls (
                                               id INTEGER PRIMARY KEY AUTOINCREMENT,
                                               PartialSaveId INTEGER NOT NULL,
                                               Referer TEXT NOT NULL,
                                               LinkInfo TEXT NOT NULL,
                                               Url TEXT NOT NULL,
                                               Filename TEXT,
                                               FOREIGN KEY (PartialSaveId) REFERENCES partial_saves(id) ON DELETE CASCADE
                                           );
                                           """;

        string[] queries = [createMainTableQuery, createSubTableQuery, createIndexQuery];
        foreach (var query in queries)
        {
            using var command = new SQLiteCommand(query, _connection);
            command.ExecuteNonQuery();
        }
    }

    public void AddPartialSave(string url, PartialSaveEntry partialSave)
    {
        var ripInfo = partialSave.RipInfo;

        lock (_databaseLock)
        {
            var openedConnection = false;

            if (_connection.State != ConnectionState.Open)
            {
                _connection.Open();
                openedConnection = true;
            }

            using var transaction = _connection.BeginTransaction();

            try
            {
                const string findExistingQuery = """
                                                 SELECT id
                                                 FROM partial_saves
                                                 WHERE Url = @Url
                                                 LIMIT 1;
                                                 """;

                var existingId = _connection.QuerySingleOrDefault<long?>(
                    findExistingQuery,
                    new
                    {
                        Url = url
                    },
                    transaction);

                if (existingId.HasValue)
                {
                    DeletePartialSave(existingId.Value, transaction);
                }
                else
                {
                    const string countQuery = """
                                              SELECT COUNT(*)
                                              FROM partial_saves;
                                              """;

                    var saveCount = _connection.ExecuteScalar<int>(
                        countQuery,
                        transaction: transaction);

                    if (saveCount >= MaxSaves)
                    {
                        // LIFO by LastUsed: remove the most recently used save, leaving those of rips in progress.
                        // If every save belongs to one, go over the limit rather than lose a rip's links
                        const string findSaveToEvictQuery = """
                                                            SELECT id
                                                            FROM partial_saves
                                                            WHERE Url NOT IN @InUse
                                                            ORDER BY LastUsed DESC, id DESC
                                                            LIMIT 1;
                                                            """;

                        var saveToEvictId = _connection.QuerySingleOrDefault<long?>(
                            findSaveToEvictQuery,
                            new { InUse = _inUse.Keys.ToList() },
                            transaction);

                        if (saveToEvictId.HasValue)
                        {
                            DeletePartialSave(saveToEvictId.Value, transaction);
                        }
                    }
                }

                const string insertPartialSaveQuery = """
                                                      INSERT INTO partial_saves
                                                      (
                                                          Url,
                                                          LastUsed,
                                                          Cookies,
                                                          Referer,
                                                          FilenameScheme,
                                                          DownloadMode,
                                                          NumUrls,
                                                          DirectoryName,
                                                          MaxConcurrentDownloads
                                                      )
                                                      VALUES
                                                      (
                                                          @Url,
                                                          @LastUsed,
                                                          @Cookies,
                                                          @Referer,
                                                          @FilenameScheme,
                                                          @DownloadMode,
                                                          @NumUrls,
                                                          @DirectoryName,
                                                          @MaxConcurrentDownloads
                                                      );

                                                      SELECT last_insert_rowid();
                                                      """;

                var partialSaveId = _connection.ExecuteScalar<long>(
                    insertPartialSaveQuery,
                    new
                    {
                        Url = url,
                        LastUsed = DateTime.UtcNow,
                        partialSave.Cookies,
                        partialSave.Referer,
                        FilenameScheme = (int)ripInfo.FilenameScheme,
                        ripInfo.DownloadMode,
                        ripInfo.NumUrls,
                        ripInfo.DirectoryName,
                        ripInfo.MaxConcurrentDownloads
                    },
                    transaction);

                const string insertPartialSaveUrlQuery = """
                                                         INSERT INTO partial_save_urls
                                                         (
                                                             PartialSaveId,
                                                             Referer,
                                                             LinkInfo,
                                                             Url,
                                                             Filename
                                                         )
                                                         VALUES
                                                         (
                                                             @PartialSaveId,
                                                             @Referer,
                                                             @LinkInfo,
                                                             @Url,
                                                             @Filename
                                                         );
                                                         """;

                var urlRows = ripInfo.Urls.Select(imageLink =>
                {
                    if (string.IsNullOrWhiteSpace(imageLink.Url))
                    {
                        throw new ArgumentException(
                            "A partial-save URL entry cannot have an empty URL.",
                            nameof(partialSave));
                    }

                    return new
                    {
                        PartialSaveId = partialSaveId,
                        Referer = imageLink.Referer ?? string.Empty,
                        LinkInfo = imageLink.LinkInfo.Name,
                        imageLink.Url,
                        imageLink.Filename
                    };
                });

                _connection.Execute(
                    insertPartialSaveUrlQuery,
                    urlRows,
                    transaction);

                transaction.Commit();

                Logger.Information(
                    "Added or replaced partial save for {Url} with NumUrls {NumUrls}",
                    url,
                    ripInfo.NumUrls);
            }
            catch
            {
                transaction.Rollback();
                throw;
            }
            finally
            {
                if (openedConnection)
                {
                    _connection.Close();
                }
            }
        }
    }

    private void DeletePartialSave(
        long partialSaveId,
        SQLiteTransaction transaction)
    {
        // Explicitly delete the child rows so this still works if SQLite foreign
        // key enforcement was not enabled for this connection.
        const string deleteUrlsQuery = """
                                       DELETE FROM partial_save_urls
                                       WHERE PartialSaveId = @PartialSaveId;
                                       """;

        const string deleteSaveQuery = """
                                       DELETE FROM partial_saves
                                       WHERE id = @PartialSaveId;
                                       """;

        var parameters = new
        {
            PartialSaveId = partialSaveId
        };

        _connection.Execute(
            deleteUrlsQuery,
            parameters,
            transaction);

        _connection.Execute(
            deleteSaveQuery,
            parameters,
            transaction);
    }

    public PartialSaveEntry? GetPartialSave(string url)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(url);

        lock (_databaseLock)
        {
            return GetPartialSaveLocked(url);
        }
    }

    private PartialSaveEntry? GetPartialSaveLocked(string url)
    {
        const string getPartialSaveQuery = """
                                           SELECT
                                               id,
                                               Cookies,
                                               Referer,
                                               FilenameScheme,
                                               DownloadMode,
                                               NumUrls,
                                               DirectoryName,
                                               MaxConcurrentDownloads
                                           FROM partial_saves
                                           WHERE Url = @Url
                                           LIMIT 1;
                                           """;

        const string getUrlsQuery = """
                                    SELECT
                                        Referer,
                                        LinkInfo,
                                        Url,
                                        Filename
                                    FROM partial_save_urls
                                    WHERE PartialSaveId = @PartialSaveId
                                    ORDER BY id;
                                    """;

        var openedConnection = false;

        if (_connection.State != ConnectionState.Open)
        {
            _connection.Open();
            openedConnection = true;
        }

        try
        {
            var row = _connection.QuerySingleOrDefault(
                getPartialSaveQuery,
                new
                {
                    Url = url
                });

            if (row == null)
            {
                return null;
            }

            var imageLinks = _connection.Query<FileLink>(
                                             getUrlsQuery,
                                             new
                                             {
                                                 PartialSaveId = (long)row.id
                                             })
                                        .ToList();

            return new PartialSaveEntry
            {
                Cookies = row.Cookies,
                Referer = row.Referer,
                RipInfo = new RipInfo
                {
                    FilenameScheme = (FilenameScheme)(int)row.FilenameScheme,
                    DownloadMode = (DownloadMode)(int)row.DownloadMode,
                    NumUrls = (int)row.NumUrls,
                    DirectoryName = row.DirectoryName,
                    Urls = imageLinks,
                    MaxConcurrentDownloads =
                        row.MaxConcurrentDownloads is not null ? (int?)row.MaxConcurrentDownloads : null
                }
            };
        }
        finally
        {
            if (openedConnection)
            {
                _connection.Close();
            }
        }
    }

    public void ClearPartialSaves()
    {
        lock (_databaseLock)
        {
            ClearPartialSavesLocked();
        }
    }

    private void ClearPartialSavesLocked()
    {
        var openedConnection = false;

        if (_connection.State != ConnectionState.Open)
        {
            _connection.Open();
            openedConnection = true;
        }

        using var transaction = _connection.BeginTransaction();

        try
        {
            // We intend to delete all data with these two statements
            _connection.Execute(
                """
                -- noinspection SqlWithoutWhereForFile
                DELETE FROM partial_save_urls;
                """,
                transaction: transaction);

            _connection.Execute(
                """
                -- noinspection SqlWithoutWhereForFile
                DELETE FROM partial_saves;
                """,
                transaction: transaction);

            transaction.Commit();

            Logger.Information("Cleared all partial saves.");
        }
        catch
        {
            transaction.Rollback();
            throw;
        }
        finally
        {
            if (openedConnection)
            {
                _connection.Close();
            }
        }
    }

    public void RemovePartialSave(string url)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(url);

        lock (_databaseLock)
        {
            var openedConnection = false;
            if (_connection.State != ConnectionState.Open)
            {
                _connection.Open();
                openedConnection = true;
            }

            using var transaction = _connection.BeginTransaction();
            try
            {
                const string findExistingQuery = """
                                                 SELECT id
                                                 FROM partial_saves
                                                 WHERE Url = @Url
                                                 LIMIT 1;
                                                 """;

                var existingId =
                    _connection.QuerySingleOrDefault<long?>(findExistingQuery, new { Url = url }, transaction);
                if (existingId.HasValue)
                {
                    DeletePartialSave(existingId.Value, transaction);
                    Logger.Information("Removed partial save for {Url}", url);
                }

                transaction.Commit();
            }
            catch
            {
                transaction.Rollback();
                throw;
            }
            finally
            {
                if (openedConnection)
                {
                    _connection.Close();
                }
            }
        }
    }

    public static void ClearCache() => Instance.ClearPartialSaves();
}