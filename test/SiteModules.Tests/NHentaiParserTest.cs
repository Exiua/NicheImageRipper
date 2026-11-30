using NHentaiApi.Models;
using NicheImageRipper.Sdk.Exceptions;
using NicheImageRipper.SiteModules.Modules.NHentai;

namespace SiteModules.Tests;

public class NHentaiParserTest
{
    [Theory]
    [InlineData("https://nhentai.net/g/123456/", 123456)]
    [InlineData("https://nhentai.net/g/123456", 123456)]
    [InlineData("https://nhentai.net/g/123456/7/", 123456)]
    [InlineData("nhentai.net/g/42/?page=2", 42)]
    [InlineData("https://nhentai.net/tag/full-color/", null)]
    [InlineData("https://nhentai.net/", null)]
    public void GalleryIdComesFromTheUrl(string url, int? expected)
    {
        Assert.Equal(expected, NHentaiParser.GetGalleryId(url));
    }

    [Fact]
    public void ImageUrlsJoinCdnServersWithPagePathsUnchanged()
    {
        var gallery = new Gallery
        {
            Pages =
            [
                new GalleryPage { Number = 2, Path = "galleries/100/2.webp" },
                new GalleryPage { Number = 1, Path = "galleries/100/1.jpg" },
                new GalleryPage { Number = 3, Path = "/galleries/100/3.webp.webp" },
            ]
        };
        var cdn = new CdnConfig { ImageServers = ["https://i1.nhentai.net", "https://i2.nhentai.net/"] };

        Assert.Equal(
        [
            "https://i1.nhentai.net/galleries/100/1.jpg",
            "https://i2.nhentai.net/galleries/100/2.webp",
            "https://i1.nhentai.net/galleries/100/3.webp.webp",
        ], NHentaiParser.GetImageUrls(gallery, cdn));
    }

    [Fact]
    public void ImageUrlsNeedAnImageServer()
    {
        var gallery = new Gallery { Pages = [new GalleryPage { Number = 1, Path = "galleries/100/1.jpg" }] };

        Assert.Throws<RipperException>(() => NHentaiParser.GetImageUrls(gallery, new CdnConfig()));
    }
}
