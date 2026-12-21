using NicheImageRipper.SiteModules.Modules.Fantia;

namespace SiteModules.Tests;

public class FantiaExpiredLinkTest
{
    // A photo link Fantia signed until 2026-12-19 17:45:00 UTC (signature left out)
    private const string PolicyUrl =
        "https://cc.fantia.jp/uploads/post_content_photo/file/19997927/2e82edfa-3dc9-4985-a73c-8407ed1e9765.jpg" +
        "?Key-Pair-Id=APKAIOCKYZS7WKBB6G7A&Policy=eyJTdGF0ZW1lbnQiOlt7IlJlc291cmNlIjoiaHR0cHM6Ly9jYy5mYW50aWEuanAvdX" +
        "Bsb2Fkcy9wb3N0X2NvbnRlbnRfcGhvdG8vZmlsZS8xOTk5NzkyNy8yZTgyZWRmYS0zZGM5LTQ5ODUtYTczYy04NDA3ZWQxZTk3NjUuanBnIi" +
        "wiQ29uZGl0aW9uIjp7IkRhdGVMZXNzVGhhbiI6eyJBV1M6RXBvY2hUaW1lIjoxNzk3NzAyMzAwfX19XX0_&Signature=x";

    private static readonly DateTimeOffset PolicyExpiry = new(2026, 12, 19, 17, 45, 0, TimeSpan.Zero);

    [Fact]
    public void ReadsCustomPolicyExpiry()
    {
        Assert.Equal(PolicyExpiry, FantiaExpiredLinkErrorHandler.GetExpiry(PolicyUrl));
    }

    [Fact]
    public void ExpiredOnlyOnceThePolicyRunsOut()
    {
        Assert.False(FantiaExpiredLinkErrorHandler.IsExpired(PolicyUrl, PolicyExpiry.AddSeconds(-1)));
        Assert.True(FantiaExpiredLinkErrorHandler.IsExpired(PolicyUrl, PolicyExpiry));
    }

    [Fact]
    public void ReadsCannedPolicyExpiry()
    {
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1797702300),
            FantiaExpiredLinkErrorHandler.GetExpiry("https://cc.fantia.jp/a.jpg?Expires=1797702300&Signature=x"));
    }

    [Theory]
    [InlineData("https://fantia.jp/posts/1/download/2")]
    [InlineData("https://cc.fantia.jp/a.jpg?Policy=not-base64!&Signature=x")]
    public void UnsignedOrUnreadableLinksNeverExpire(string url)
    {
        Assert.Null(FantiaExpiredLinkErrorHandler.GetExpiry(url));
        Assert.False(FantiaExpiredLinkErrorHandler.IsExpired(url, DateTimeOffset.MaxValue));
    }

    [Fact]
    public void RefreshPathIgnoresTheSignature()
    {
        Assert.Equal(
            "https://cc.fantia.jp/uploads/post_content_photo/file/19997927/2e82edfa-3dc9-4985-a73c-8407ed1e9765.jpg",
            FantiaParser.GetRefreshPath(PolicyUrl));
        Assert.Equal(FantiaParser.GetRefreshPath(PolicyUrl),
            FantiaParser.GetRefreshPath(PolicyUrl.Replace("Signature=x", "Signature=y")));
    }

    [Fact]
    public void TextLinksHaveNoRefreshPath()
    {
        Assert.Null(FantiaParser.GetRefreshPath("text:https://example.com/embed"));
    }
}
