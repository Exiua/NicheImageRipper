using System.Xml.Linq;
using NHentaiApi.Models;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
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

    [Theory]
    [InlineData(0, 20, "https://i1.nhentai.net/galleries/100/1.jpg", "001.jpg")]
    [InlineData(9, 20, "https://i1.nhentai.net/galleries/100/10.webp.webp", "010.webp")]
    [InlineData(41, 1200, "https://i1.nhentai.net/galleries/100/42.png?x=1", "0042.png")]
    public void PageFilenamesAreZeroPaddedPositions(int index, int pageCount, string url, string expected)
    {
        Assert.Equal(expected, NHentaiParser.GetPageFilename(index, pageCount, url));
    }

    [Fact]
    public void ComicInfoCarriesTheTags()
    {
        var gallery = new Gallery
        {
            Id = 123,
            Title = new GalleryTitle { English = "An English Title", Japanese = "日本語" },
            UploadDate = 1700000000, // 2023-11-14 UTC
            Scanlator = "",
            Tags =
            [
                new GalleryTag { Type = "tag", Name = "full color" },
                new GalleryTag { Type = "tag", Name = "sole female" },
                new GalleryTag { Type = "artist", Name = "some artist" },
                new GalleryTag { Type = "group", Name = "some circle" },
                new GalleryTag { Type = "parody", Name = "original" },
                new GalleryTag { Type = "character", Name = "someone" },
                new GalleryTag { Type = "language", Name = "translated" },
                new GalleryTag { Type = "language", Name = "english" },
                new GalleryTag { Type = "category", Name = "doujinshi" },
            ],
            Pages =
            [
                new GalleryPage { Number = 2, Path = "galleries/1/2.jpg", Width = 800, Height = 1200 },
                new GalleryPage { Number = 1, Path = "galleries/1/1.jpg", Width = 900, Height = 1300 },
            ],
        };

        var xml = NHentaiParser.BuildComicInfo(gallery, 2);
        var root = XDocument.Parse(xml).Root!;
        string? Value(string name) => root.Element(name)?.Value;

        Assert.StartsWith("<?xml", xml);
        Assert.Equal("ComicInfo", root.Name.LocalName);
        Assert.Equal("An English Title", Value("Title"));
        Assert.Equal("full color, sole female", Value("Tags"));
        Assert.Equal("some artist", Value("Writer"));
        Assert.Equal("some artist", Value("Penciller"));
        Assert.Equal("some circle", Value("Teams"));
        Assert.Equal("original", Value("SeriesGroup"));
        Assert.Equal("someone", Value("Characters"));
        Assert.Equal("doujinshi", Value("Genre"));
        Assert.Equal("en", Value("LanguageISO"));
        Assert.Equal("YesAndRightToLeft", Value("Manga"));
        Assert.Equal("2023", Value("Year"));
        Assert.Equal("11", Value("Month"));
        Assert.Equal("14", Value("Day"));
        Assert.Equal("2", Value("PageCount"));
        Assert.Equal("https://nhentai.net/g/123/", Value("Web"));
        Assert.Equal("日本語", Value("LocalizedSeries"));
        Assert.Null(root.Element("ScanInformation"));

        var pages = root.Element("Pages")!.Elements("Page").ToList();
        Assert.Equal("FrontCover", pages[0].Attribute("Type")?.Value);
        Assert.Equal("900", pages[0].Attribute("ImageWidth")?.Value);
        Assert.Equal("1", pages[1].Attribute("Image")?.Value);
        Assert.Null(pages[1].Attribute("Type"));
    }

    [Fact]
    public void ComicInfoDataUrlIsWrittenAsComicInfoXml()
    {
        var link = FileLink.WithFilename("data:application/xml;base64,PENvbWljSW5mby8+",
            NHentaiParser.ComicInfoFilename, FilenameScheme.Original, linkInfo: LinkInfo.Base64);

        Assert.Equal(LinkInfo.Base64, link.LinkInfo);
        Assert.Equal("ComicInfo.xml", link.Filename);
    }
}
