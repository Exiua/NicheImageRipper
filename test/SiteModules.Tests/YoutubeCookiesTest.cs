using NicheImageRipper.Sdk.Exceptions;
using NicheImageRipper.SiteModules.Modules.Youtube;

namespace SiteModules.Tests;

public class YoutubeCookiesTest
{
    private const string Header = "# Netscape HTTP Cookie File";

    [Fact]
    public void NetscapeExportIsKeptWithCommentsDropped()
    {
        var pasted = "# Netscape HTTP Cookie File\r\n# comment\r\n" +
                     ".youtube.com\tTRUE\t/\tTRUE\t1800000000\tSID\tabc\r\n" +
                     "#HttpOnly_.youtube.com\tTRUE\t/\tTRUE\t1800000000\tHSID\tdef\r\n";

        var lines = YoutubeCookies.ToNetscape(pasted).Split('\n', StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal([
            Header,
            ".youtube.com\tTRUE\t/\tTRUE\t1800000000\tSID\tabc",
            "#HttpOnly_.youtube.com\tTRUE\t/\tTRUE\t1800000000\tHSID\tdef",
        ], lines);
    }

    [Fact]
    public void TabsPastedAsSpacesAreRepairedAndHeaderAdded()
    {
        var pasted = ".youtube.com  TRUE  /  TRUE  1800000000  SID  abc\n" +
                     ".youtube.com TRUE / TRUE 1800000000 EMPTY";

        var lines = YoutubeCookies.ToNetscape(pasted).Split('\n', StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal([
            Header,
            ".youtube.com\tTRUE\t/\tTRUE\t1800000000\tSID\tabc",
            ".youtube.com\tTRUE\t/\tTRUE\t1800000000\tEMPTY\t",
        ], lines);
    }

    [Fact]
    public void CookieHeaderBecomesYoutubeCookies()
    {
        var lines = YoutubeCookies.ToNetscape("Cookie: SID=abc; HSID=d=ef")
                                  .Split('\n', StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(3, lines.Length);
        Assert.Equal(Header, lines[0]);
        var sid = lines[1].Split('\t');
        Assert.Equal([".youtube.com", "TRUE", "/", "TRUE"], sid[..4]);
        Assert.True(long.Parse(sid[4]) > DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        Assert.Equal(["SID", "abc"], sid[5..]);
        Assert.Equal(["HSID", "d=ef"], lines[2].Split('\t')[5..]);
    }

    [Theory]
    [InlineData("   ")]
    [InlineData("not cookies at all")]
    [InlineData(".google.com\tTRUE\t/\tTRUE\t1800000000\tSID\tabc")]
    [InlineData(".youtube.com\tTRUE\t/\tTRUE\tsoon\tSID\tabc")]
    public void BadInputIsRejected(string pasted)
    {
        Assert.Throws<RipperException>(() => YoutubeCookies.ToNetscape(pasted));
    }
}
