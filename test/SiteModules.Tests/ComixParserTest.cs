using System.Buffers.Binary;
using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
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
    public void SignatureIsTruncatedHmacOfTheCanonicalUrl()
    {
        var hmacKey = Encoding.UTF8.GetBytes("comix-test-key");
        var siteKey = ComixSiteKey.FromMaterial("k1", MakeMaterial(hmacKey, new byte[1024]));
        KeyValuePair<string, string>[] query = [new("page", "2"), new("order[number]", "desc")];

        var expected = HMACSHA256.HashData(hmacKey, "/manga/abc/chapters?order[number]=desc&page=2"u8);

        Assert.Equal($"k1.{Base64Url.EncodeToString(expected.AsSpan(0, 12))}",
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
    public void DecryptXorsWithTheMaskFromTheGivenOffset()
    {
        var mask = Enumerable.Range(0, 1024).Select(i => (byte)(i * 31 + 5)).ToArray();
        var siteKey = ComixSiteKey.FromMaterial("k1", MakeMaterial([1, 2, 3], mask));
        var plain = Encoding.UTF8.GetBytes("{\"result\":{\"title\":\"Test\"}}");
        const int start = 1020 + 1024 * 3; // wraps around the end of the mask
        var data = new byte[plain.Length + 2];
        BinaryPrimitives.WriteUInt16BigEndian(data, start);
        for (var i = 0; i < plain.Length; i++)
        {
            data[i + 2] = (byte)(plain[i] ^ mask[(start + i) % 1024]);
        }

        Assert.Equal("{\"result\":{\"title\":\"Test\"}}", siteKey.Decrypt(Convert.ToBase64String(data)));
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
    public void OneChapterPerNumberPreferringOfficialThenVotesThenNewest()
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

        Assert.Equal([4, 5, 2, 8], ComixParser.SelectChapters(chapters).Select(c => c.Id));
    }

    [Fact]
    public void PageFilenamesCarryVolumeChapterAndPage()
    {
        var label = ComixParser.GetChapterLabel(new ComixChapter { Number = 12.5, Volume = 3 });
        var links = ComixParser.GetPageLinks(label,
            ["https://cdn.example/a/001.webp?x=1", "https://cdn.example/a/002.jpg"], FilenameScheme.Original);

        Assert.Equal("3-12.5", label);
        Assert.Equal("12", ComixParser.GetChapterLabel(new ComixChapter { Number = 12 }));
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
