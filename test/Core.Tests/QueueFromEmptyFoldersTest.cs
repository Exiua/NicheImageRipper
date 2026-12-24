using NicheImageRipper.Core.DataStructures;
using NicheImageRipper.Core.History;
using NicheImageRipper.Sdk.Configuration;
using Ripper = NicheImageRipper.Core.NicheImageRipper;

namespace NicheImageRipper.Core.Tests;

/// <summary>Uses the shared history database and a temp save path, so it's in the data folder collection.</summary>
[Collection(DataFolderCollection.Name)]
public sealed class QueueFromEmptyFoldersTest : IDisposable
{
    private readonly GeneralConfig _config = Config.Instance;
    private readonly string _originalSavePath;
    private readonly string _savePath = Path.Combine(Path.GetTempPath(), $"nir-empty-folders-{Guid.NewGuid():N}");
    private readonly Ripper _ripper = new();

    public QueueFromEmptyFoldersTest()
    {
        _originalSavePath = _config.SavePath;
        _config.SavePath = _savePath;
        Directory.CreateDirectory(_savePath);
    }

    public void Dispose()
    {
        _ripper.Dispose();
        _config.SavePath = _originalSavePath;
        Directory.Delete(_savePath, recursive: true);
    }

    /// <summary>Makes a folder in the save path with a history entry, returning the entry's URL.</summary>
    private string Folder(string prefix, params string[] files)
    {
        var name = $"{prefix}-{Guid.NewGuid():N}";
        var url = $"https://example.com/{name}";
        var dir = Directory.CreateDirectory(Path.Combine(_savePath, name)).FullName;
        foreach (var file in files)
        {
            var path = Path.Combine(dir, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "x");
        }

        HistoryManager.Instance.InsertHistoryRecord(new HistoryEntry
        {
            DirectoryName = name,
            Url = url,
            Date = DateTime.Now,
            NumUrls = 1,
        });
        return url;
    }

    [Fact]
    public void QueuesOnlyFoldersWithNoFilesAnywhere()
    {
        var empty = Folder("empty");
        var onlyEmptySubfolder = Folder("empty-sub");
        Directory.CreateDirectory(Path.Combine(_savePath, new Uri(onlyEmptySubfolder).Segments[^1], "sub"));
        var withFiles = Folder("files", "1.jpg");
        var withNestedFiles = Folder("nested", Path.Combine("sub", "1.jpg"));
        Directory.CreateDirectory(Path.Combine(_savePath, "no-history"));

        var updates = 0;
        _ripper.OnUrlQueueUpdated += () => updates++;
        var queued = _ripper.QueueUrlsFromEmptyDirectories();

        Assert.Equal(new[] { empty, onlyEmptySubfolder }.Order(), queued.Order());
        Assert.Equal(queued, _ripper.GetUrlQueueSnapshot());
        Assert.DoesNotContain(withFiles, queued);
        Assert.DoesNotContain(withNestedFiles, queued);
        Assert.Equal(1, updates);
    }

    [Fact]
    public void DoesNotQueueUrlsAlreadyQueued()
    {
        var empty = Folder("empty");
        _ripper.ForceQueueUrls(empty);

        Assert.Empty(_ripper.QueueUrlsFromEmptyDirectories());
        Assert.Equal([empty], _ripper.GetUrlQueueSnapshot());
    }

    [Fact]
    public void MissingSavePathQueuesNothing()
    {
        _config.SavePath = Path.Combine(_savePath, "missing");

        Assert.Empty(_ripper.QueueUrlsFromEmptyDirectories());
    }
}
