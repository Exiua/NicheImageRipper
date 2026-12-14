using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.SiteModules.Modules.Comix;
using NicheImageRipper.SiteModules.Modules.Generic;

namespace SiteModules.Tests;

public class ChapterItemKeysTest
{
    private static GalleryUpdateContext Context(GalleryUpdateStrategy strategy, params string[] keys) =>
        new(strategy, null, keys.ToHashSet());

    [Fact]
    public void PagesAreKeyedByChapterAndIndex()
    {
        var keys = new ChapterItemKeys();
        keys.AddChapter("series/abc/chapter-1", ["https://cdn.example/1.jpg", "https://cdn.example/2.jpg"]);

        Assert.Equal("chapter:series/abc/chapter-1/0", keys.Get(Link("https://cdn.example/1.jpg")));
        Assert.Equal("chapter:series/abc/chapter-1/1", keys.Get(Link("https://cdn.example/2.jpg")));
        Assert.Equal("https://cdn.example/other.jpg", keys.Get(Link("https://cdn.example/other.jpg")));
    }

    [Fact]
    public void RepeatedUrlKeepsItsFirstKey()
    {
        // RipInfo keeps only the first of repeated URLs, so that's the item the key belongs to
        var keys = new ChapterItemKeys();
        keys.AddChapter("1", ["https://cdn.example/credits.jpg"]);
        keys.AddChapter("2", ["https://cdn.example/a.jpg", "https://cdn.example/credits.jpg"]);

        Assert.Equal("chapter:1/0", keys.Get(Link("https://cdn.example/credits.jpg")));
    }

    [Fact]
    public void KnownChaptersComeFromKnownKeys()
    {
        var context = Context(GalleryUpdateStrategy.NewItemsOnly,
            ChapterItemKeys.Format("series/abc/chapter-1", 0), ChapterItemKeys.Format("series/abc/chapter-1", 1),
            ChapterItemKeys.Format("42", 0), "https://cdn.example/not-a-chapter-key.jpg", "chapter:");

        var chapters = ChapterItemKeys.GetChaptersToSkip(context);

        Assert.Equal(2, chapters.Count);
        Assert.Contains("series/abc/chapter-1", chapters);
        Assert.Contains("42", chapters);
    }

    [Fact]
    public void OnlyNewItemsOnlySkipsChapters()
    {
        string[] keys = [ChapterItemKeys.Format("1", 0)];

        Assert.Empty(ChapterItemKeys.GetChaptersToSkip(null));
        Assert.Empty(ChapterItemKeys.GetChaptersToSkip(Context(GalleryUpdateStrategy.FullDiff, keys)));
        Assert.Equal(["1"], ChapterItemKeys.GetChaptersToSkip(Context(GalleryUpdateStrategy.NewItemsOnly, keys)));
    }

    [Theory]
    [InlineData("https://toonily.com/serie/abc/chapter-1/", "serie/abc/chapter-1")]
    [InlineData("https://toonily.me/serie/abc/chapter-1/", "serie/abc/chapter-1")]
    [InlineData("/title/123-abc/456-chapter-1", "title/123-abc/456-chapter-1")]
    public void ChapterFromUrlIsThePath(string url, string expected)
    {
        Assert.Equal(expected, ChapterItemKeys.ChapterFromUrl(url));
    }

    [Fact]
    public void FormatMatchesComix()
    {
        Assert.Equal(ComixParser.GetItemKey(7, 3), ChapterItemKeys.Format("7", 3));
    }

    private static FileLink Link(string url) => FileLink.WithFilename(url, "", FilenameScheme.Original);
}
