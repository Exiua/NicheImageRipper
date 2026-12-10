using NicheImageRipper.Core.DataStructures;
using NicheImageRipper.Core.FileDownloading;

namespace NicheImageRipper.Core.Tests;

/// <summary>Runs in a temp data folder. Each test uses its own URLs, since the store is process-wide.</summary>
[Collection(DataFolderCollection.Name)]
public class RipResumeStoreTest
{
    private static string UniqueUrl() => $"https://example.com/gallery-{Guid.NewGuid():N}";

    [Fact]
    public async Task UnknownUrlHasNoPosition()
    {
        var url = UniqueUrl();

        Assert.Null(await RipResumeStore.ReadPositionAsync(url));
        Assert.False(RipResumeStore.HasPosition(url));
        Assert.False(await RipResumeStore.IncrementPositionAsync(url));
    }

    [Fact]
    public async Task PositionsAreKeptPerUrl()
    {
        var first = UniqueUrl();
        var second = UniqueUrl();

        await RipResumeStore.SavePositionAsync(first, 5);
        await RipResumeStore.SavePositionAsync(second, 9);
        RipResumeStore.DeletePosition(second);

        Assert.Equal(5, await RipResumeStore.ReadPositionAsync(first));
        Assert.Null(await RipResumeStore.ReadPositionAsync(second));
    }

    [Fact]
    public async Task IncrementMovesPositionOn()
    {
        var url = UniqueUrl();
        await RipResumeStore.SavePositionAsync(url, 3);

        Assert.True(await RipResumeStore.IncrementPositionAsync(url));
        Assert.Equal(4, await RipResumeStore.ReadPositionAsync(url));
    }

    [Fact]
    public async Task UrlsContainingSeparatorRoundTrip()
    {
        var url = $"{UniqueUrl()}/a|b";
        await RipResumeStore.SavePositionAsync(url, 7);

        Assert.Equal(7, await RipResumeStore.ReadPositionAsync(url));
    }

    [Fact]
    public async Task ClearRemovesOnlyThatUrl()
    {
        var cleared = UniqueUrl();
        var kept = UniqueUrl();
        await RipResumeStore.SavePositionAsync(cleared, 1);
        RipResumeStore.SaveState(cleared, NewState());
        await RipResumeStore.SavePositionAsync(kept, 2);
        RipResumeStore.SaveState(kept, NewState());

        RipResumeStore.Clear(cleared);

        Assert.False(RipResumeStore.HasPosition(cleared));
        Assert.False(RipResumeStore.HasState(cleared));
        Assert.True(RipResumeStore.HasPosition(kept));
        Assert.NotNull(RipResumeStore.ReadState(kept));
    }

    private static RipState NewState() => new()
    {
        DownloadStats = new DownloadStats(),
        FilesHashes = new IndexedHashes().Serialize(),
    };
}
