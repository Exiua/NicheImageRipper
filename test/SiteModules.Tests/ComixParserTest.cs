using System.Buffers.Binary;
using System.Buffers.Text;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.SiteModules.Modules.Comix;
using NicheImageRipper.SiteModules.Modules.Comix.Models;

namespace SiteModules.Tests;

public class ComixParserTest
{
    [Theory]
    [InlineData(0)]
    [InlineData(55)]
    [InlineData(56)]
    [InlineData(64)]
    [InlineData(200)]
    public void CompressionFromTheInitialStateIsSha256(int length)
    {
        var data = Enumerable.Range(0, length).Select(i => (byte)(i * 7)).ToArray();

        Assert.Equal(SHA256.HashData(data), Sha256Compression.Hash(Sha256Compression.InitialState, data));
    }

    [Fact]
    public void SignatureIsTruncatedHmacOfThePrefixedCanonicalUrl()
    {
        var hmacKey = Encoding.UTF8.GetBytes("comix-test-key");
        var siteKey = ComixSiteKey.FromMaterial("k1", MakeMaterial(hmacKey, new byte[1024]));
        KeyValuePair<string, string>[] query = [new("page", "2"), new("order[number]", "desc")];

        var expected = HMACSHA256.HashData(hmacKey, "z|/manga/abc/chapters?order[number]=desc&page=2"u8);

        Assert.Equal($"k1~{Base64Url.EncodeToString(expected.AsSpan(0, 12))}",
            siteKey.Sign("/api/v1/manga/abc/chapters", query));
    }

    [Fact]
    public void CanonicalQueryIsSortedWithNumberedArraysAndNoSignature()
    {
        KeyValuePair<string, string>[] query =
        [
            new("page", "1"),
            new("genres_in[]", "7"),
            new("order[number]", "desc"),
            new("genres_in[]", "6"),
            new("_", "old-signature")
        ];

        Assert.Equal("/manga?genres_in[0]=7&genres_in[1]=6&order[number]=desc&page=1",
            ComixSiteKey.Canonicalize("/api/v1/manga", query));
        Assert.Equal("/manga/abc", ComixSiteKey.Canonicalize("/api/v1/manga/abc", []));
    }

    [Fact]
    public void DecryptXorsWithTheMaskFromTheGivenOffsetThenInflates()
    {
        var mask = Enumerable.Range(0, 1024).Select(i => (byte)(i * 31 + 5)).ToArray();
        var siteKey = ComixSiteKey.FromMaterial("k1", MakeMaterial([1, 2, 3], mask));
        var compressed = new MemoryStream();
        using (var deflater = new DeflateStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            deflater.Write("{\"result\":{\"title\":\"Test\"}}"u8);
        }

        var plain = compressed.ToArray();
        const int start = 1020 + 1024 * 3; // wraps around the end of the mask
        var data = new byte[plain.Length + 2];
        BinaryPrimitives.WriteUInt16BigEndian(data, start);
        for (var i = 0; i < plain.Length; i++)
        {
            data[i + 2] = (byte)(plain[i] ^ mask[(start + i) % 1024]);
        }

        Assert.Equal("{\"result\":{\"title\":\"Test\"}}", siteKey.Decrypt(data));
    }

    [Fact]
    public void KeyIsReadFromTheSecureModule()
    {
        // Shaped like the module: state on a global holder object, read from browser globals, a browser API the
        // stand-ins don't cover failing once the key is set up, and an export list
        const string source = """
            const g=globalThis,vm=g.vm_ab12||(g.vm_ab12={"__proto__":null});
            vm.f={kid:"k"+location.host.length+navigator.appCodeName.length,material(){const m=new Uint8Array(1088);for(let i=0;i<1088;i++)m[i]=(i*7)&255;return m}};
            document.createElement("div");
            export{vm as a};
            """;
        var material = Enumerable.Range(0, 1088).Select(i => (byte)(i * 7)).ToArray();
        KeyValuePair<string, string>[] query = [new("page", "1")];

        var key = ComixKeyReader.Read(source, "https://comix.to", "Mozilla/5.0");

        Assert.NotNull(key);
        Assert.Equal("k87", key.Id);
        Assert.Equal(ComixSiteKey.FromMaterial("k87", material).Sign("/api/v1/manga", query),
            key.Sign("/api/v1/manga", query));
    }

    [Fact]
    public void ScriptsWithoutAKeyGiveNone()
    {
        Assert.Null(ComixKeyReader.Read("""globalThis.vm={f:{kid:"k1",material(){return new Uint8Array(16)}}};""",
            "https://comix.to", "Mozilla/5.0"));
    }

    [Theory]
    [InlineData("https://comix.to/title/abc12-some-name", "https://comix.to", "abc12", null, null)]
    [InlineData("https://comix.to/title/abc12-some-name/", "https://comix.to", "abc12", null, null)]
    [InlineData("https://www.comix.ws/title/abc12-some-name/1234567-chapter-5", "https://comix.ws", "abc12", 1234567,
        "5")]
    [InlineData("comix.to/title/abc12/99-chapter-12.5?page=3", "https://comix.to", "abc12", 99, "12.5")]
    public void UrlsGiveTheTitleAndChapter(string url, string origin, string mangaId, int? chapterId, string? label)
    {
        Assert.Equal(new ComixParser.ComixUrl(origin, mangaId, chapterId, label), ComixParser.ComixUrl.Parse(url));
    }

    [Theory]
    [InlineData("https://comix.to/")]
    [InlineData("https://comix.to/browse")]
    [InlineData("https://example.com/title/abc12-x")]
    public void OtherUrlsAreNotTitles(string url)
    {
        Assert.Null(ComixParser.ComixUrl.Parse(url));
    }

    [Fact]
    public void OfficialUploadsWinThenVotesThenNewest()
    {
        ComixChapter[] chapters =
        [
            new() { Id = 1, Number = 2, Votes = 10 },
            new() { Id = 2, Number = 2, Votes = 0, IsOfficial = true },
            new() { Id = 3, Number = 1, Votes = 5 },
            new() { Id = 4, Number = 1, Votes = 9 },
            new() { Id = 5, Number = 1.5, Votes = 1, Group = new ComixUploader { Id = 10702 } },
            new() { Id = 6, Number = 1.5, Votes = 50 },
            new() { Id = 7, Number = 3, Votes = 2 },
            new() { Id = 8, Number = 3, Votes = 2 }
        ];

        Assert.Equal([4, 5, 2, 8], PickIds(ComixChapterSelector.Select(chapters, null, Known())));
    }

    [Fact]
    public void ChaptersStayWithOneGroupWhereItCan()
    {
        ComixChapter[] chapters =
        [
            Upload(1, 1, group: 1),
            Upload(2, 1, group: 2, votes: 9), // group 1 covers more chapters
            Upload(3, 2, group: 1),
            Upload(4, 2, group: 2, votes: 10), // same group as chapter 1
            Upload(5, 3, group: 2),
            Upload(6, 4, group: 1, votes: 50),
            Upload(7, 4, group: 2), // chapter 3 was only uploaded by group 2
            Upload(8, 5, group: 1),
            Upload(9, 6, group: 1),
        ];

        Assert.Equal([1, 3, 5, 7, 8, 9], PickIds(ComixChapterSelector.Select(chapters, null, Known())));
    }

    [Theory]
    [InlineData(ComixGroupFallback.AnyGroup, new[] { 1, 3, 4 }, new string[0])]
    [InlineData(ComixGroupFallback.Skip, new[] { 1, 4 }, new[] { "2" })]
    public void OnlyAllowedGroupsUnlessNoneUploadedTheChapter(ComixGroupFallback fallback, int[] expected,
                                                              string[] skipped)
    {
        var groups = new ComixSeriesGroups { Series = "abc12", Groups = ["group a", " 2 "], Fallback = fallback };
        ComixChapter[] chapters =
        [
            Upload(1, 1, group: 1, name: "Group A"),
            Upload(2, 1, group: 3, votes: 50),
            Upload(3, 2, group: 3),
            Upload(4, 3, group: 2),
            Upload(5, 3, group: 3, votes: 50),
        ];

        var selection = ComixChapterSelector.Select(chapters, groups, Known());

        Assert.Equal(expected, PickIds(selection));
        Assert.Equal(skipped, selection.Skipped);
    }

    [Fact]
    public void ChaptersAlreadyRippedKeepTheirUpload()
    {
        var groups = new ComixSeriesGroups { Series = "abc12", Groups = ["2"] };
        ComixChapter[] chapters = [Upload(10, 1, group: 1), Upload(11, 1, group: 2, votes: 99)];

        Assert.Equal([10], PickIds(ComixChapterSelector.Select(chapters, groups, Known(10))));
    }

    [Fact]
    public void NumbersRestartingEachVolumeAreSeparateChapters()
    {
        ComixChapter[] chapters =
        [
            Upload(1, 1, group: 1, volume: 1),
            Upload(2, 1, group: 1, volume: 2),
            Upload(3, 1, group: 2), // no volume: takes the first volume group 2 has no upload in
            Upload(4, 1, group: 3, volume: 2),
        ];

        var picks = ComixChapterSelector.Select(chapters, null, Known()).Picks;

        Assert.Equal(["1-1", "2-1"], picks.Select(p => p.Label));
        Assert.Equal([1, 2], picks.Select(p => p.Chapter.Id));
    }

    [Fact]
    public void ExtrasSharingANumberAreSeparateChapters()
    {
        ComixChapter[] chapters = [Upload(1, 0, group: 1), Upload(2, 0, group: 1), Upload(3, 0, group: 2)];

        var picks = ComixChapterSelector.Select(chapters, null, Known()).Picks;

        Assert.Equal(["0", "0_2"], picks.Select(p => p.Label));
        Assert.Equal([1, 2], picks.Select(p => p.Chapter.Id));
    }

    [Fact]
    public void SameNumberFromDifferentGroupsIsOneChapterWhateverTheVolume()
    {
        ComixChapter[] chapters = [Upload(1, 20, group: 1, volume: 3), Upload(2, 20, group: 2, votes: 5)];

        var picks = ComixChapterSelector.Select(chapters, null, Known()).Picks;

        Assert.Equal("20", Assert.Single(picks).Label);
    }

    [Theory]
    [InlineData("abc12", true)]
    [InlineData("ABC12-some-name", true)]
    [InlineData("https://comix.to/title/abc12-some-name/99-chapter-1", true)]
    [InlineData("xyz99", false)]
    [InlineData("", false)]
    public void SeriesEntriesMatchByIdOrUrl(string series, bool expected)
    {
        Assert.Equal(expected, new ComixSeriesGroups { Series = series }.Matches("abc12"));
    }

    [Fact]
    public void AllowedGroupsMatchIdsAndNamesOrTheUploaderWithoutAGroup()
    {
        var groups = new ComixSeriesGroups { Groups = ["307", "Violet Scans", "someone"] };

        Assert.True(groups.Allows(Upload(1, 1, group: 307)));
        Assert.True(groups.Allows(Upload(1, 1, group: 5, name: "violet scans")));
        Assert.True(groups.Allows(new ComixChapter { Creator = new ComixUploader { Id = 8, Name = "Someone" } }));
        Assert.False(groups.Allows(Upload(1, 1, group: 5)));
        Assert.True(new ComixSeriesGroups().Allows(Upload(1, 1, group: 5)));
    }

    [Fact]
    public void KnownChaptersComeFromPageItemKeys()
    {
        var context = new GalleryUpdateContext(GalleryUpdateStrategy.NewItemsOnly, null,
            new HashSet<string>
            {
                ComixParser.GetItemKey(5, 0), ComixParser.GetItemKey(5, 1), ComixParser.GetItemKey(9, 0),
                "https://cdn.example/a/001.webp"
            });

        Assert.Equal("chapter:5/0", ComixParser.GetItemKey(5, 0));
        Assert.Equal([5, 9], ComixParser.GetKnownChapterIds(context).Order());
        Assert.Empty(ComixParser.GetKnownChapterIds(null));
    }

    [Fact]
    public void PageFilenamesCarryTheChapterLabelAndPage()
    {
        var links = ComixParser.GetPageLinks("3-12.5",
            ["https://cdn.example/a/001.webp?x=1", "https://cdn.example/a/002.jpg"], FilenameScheme.Original);

        Assert.Equal(["3-12.5-1.webp", "3-12.5-2.jpg"], links.Select(l => l.Filename));
    }

    [Theory]
    [InlineData("b", "a", true)]
    [InlineData("10", "z", true)]
    [InlineData("a", "b", false)]
    [InlineData("a", "a", false)]
    [InlineData("not-base36", "a", false)]
    public void NewerBuildsHaveBiggerBase36Ids(string theirs, string ours, bool expected)
    {
        Assert.Equal(expected, ComixParser.IsNewerBuild(theirs, ours));
    }

    private static ComixChapter Upload(int id, double number, int group, int votes = 0, int volume = 0,
                                       string? name = null) =>
        new()
        {
            Id = id, Number = number, Volume = volume, Votes = votes,
            Group = new ComixUploader { Id = group, Name = name ?? $"Group {group}" }
        };

    private static HashSet<int> Known(params int[] ids) => [..ids];

    private static List<int> PickIds(ComixChapterSelection selection) =>
        selection.Picks.Select(p => p.Chapter.Id).ToList();

    /// <summary>Key material the way the site ships it: HMAC inner and outer states for the key, then the mask.</summary>
    private static byte[] MakeMaterial(byte[] hmacKey, byte[] mask)
    {
        var material = new byte[ComixSiteKey.MaterialLength];
        WriteState(0, 0x36);
        WriteState(32, 0x5c);
        mask.CopyTo(material, 64);
        return material;

        void WriteState(int offset, byte pad)
        {
            var block = new byte[64];
            hmacKey.CopyTo(block, 0);
            for (var i = 0; i < block.Length; i++)
            {
                block[i] ^= pad;
            }

            var state = Sha256Compression.InitialState.ToArray();
            Sha256Compression.ProcessBlock(state, block);
            for (var i = 0; i < 8; i++)
            {
                BinaryPrimitives.WriteUInt32BigEndian(material.AsSpan(offset + i * 4), state[i]);
            }
        }
    }
}
