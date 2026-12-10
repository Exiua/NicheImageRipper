using NicheImageRipper.Core.PartialSaves;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.SiteParsing;

namespace NicheImageRipper.Core.Tests;

/// <summary>
///     Runs against a real database in a temp data folder. <see cref="PartialSaveManager"/> is a process-wide
///     singleton, so each test uses its own URLs.
/// </summary>
[Collection(DataFolderCollection.Name)]
public class PartialSaveManagerTest
{
    private const int MoreThanMaxSaves = 12;

    private static PartialSaveManager Saves => PartialSaveManager.Instance;

    private static string UniqueUrl() => $"https://example.com/gallery-{Guid.NewGuid():N}";

    private static PartialSaveEntry Entry() => new()
    {
        Cookies = "",
        Referer = "",
        RipInfo = new RipInfo { Urls = [], NumUrls = 0, DirectoryName = "dir (Example)" },
    };

    [Fact]
    public void SaveInUseIsNotEvicted()
    {
        FillToLimit();
        var url = UniqueUrl();
        using (Saves.MarkInUse(url))
        {
            Saves.AddPartialSave(url, Entry());
            Saves.AddPartialSave(UniqueUrl(), Entry());

            Assert.NotNull(Saves.GetPartialSave(url));
        }

        Saves.RemovePartialSave(url);
    }

    /// <summary>Adds saves until there are at least as many as the manager keeps, so the next new one evicts.</summary>
    private static void FillToLimit()
    {
        for (var i = 0; i < MoreThanMaxSaves; i++)
        {
            Saves.AddPartialSave(UniqueUrl(), Entry());
        }
    }

    [Fact]
    public void SaveIsEvictableOnceNoLongerInUse()
    {
        FillToLimit();
        var url = UniqueUrl();
        Saves.MarkInUse(url).Dispose();
        Saves.AddPartialSave(url, Entry());

        // The newest save is the one evicted, so the next save replaces it
        Saves.AddPartialSave(UniqueUrl(), Entry());

        Assert.Null(Saves.GetPartialSave(url));
    }
}
