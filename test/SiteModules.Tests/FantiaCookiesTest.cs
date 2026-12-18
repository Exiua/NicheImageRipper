using NicheImageRipper.SiteModules.Modules.Fantia;

namespace SiteModules.Tests;

public class FantiaCookiesTest
{
    [Fact]
    public void BareValuesArePositional()
    {
        Assert.Equal(("abc", "def"), FantiaParser.ReadCookies(["abc", "def"]));
        Assert.Equal(("abc", (string?)null), FantiaParser.ReadCookies(["abc"]));
    }

    [Fact]
    public void NamedValuesInAnyOrder()
    {
        Assert.Equal(("abc", "def"), FantiaParser.ReadCookies(["login_secure_id=def", "_session_id=abc"]));
    }

    [Fact]
    public void PastedCookieHeader()
    {
        Assert.Equal(("abc", "def"),
            FantiaParser.ReadCookies(["_session_id=abc; _f_age_c_1=1; login_secure_id=def; other=x"]));
    }

    [Fact]
    public void MissingSessionIsNull()
    {
        Assert.Equal(((string?)null, (string?)null), FantiaParser.ReadCookies([]));
        Assert.Null(FantiaParser.ReadCookies(["login_secure_id=def"]).SessionId);
    }
}
