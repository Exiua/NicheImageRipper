using System.Xml.Linq;
using NicheImageRipper.SiteModules.Modules.Hitomi;

namespace SiteModules.Tests;

public class HitomiParserTest
{
    private const string Hash = "5037650bcff9b09f36b6710326128a943e1e29b5584c1d7f02ebf905ec2d45e0";

    // Trimmed from the live gg.js
    private const string GgJs = """
                                'use strict';
                                gg = { m: function(g) {
                                var o = 0;
                                switch (g) {
                                case 1661:
                                case 385:
                                case 94:
                                o = 1; break;
                                }
                                return o;
                                },
                                s: function(h) { var m = /(..)(.)$/.exec(h); return parseInt(m[2]+m[1], 16).toString(10); },
                                b: '1798081201/'
                                };
                                """;

    [Theory]
    [InlineData("https://hitomi.la/doujinshi/some-title-日本語-4427225.html", 4427225)]
    [InlineData("https://hitomi.la/doujinshi/title-with-2024-in-it-english-123.html#1", 123)]
    [InlineData("https://hitomi.la/reader/4427225.html#3", 4427225)]
    [InlineData("https://hitomi.la/galleries/1000000.html", 1000000)]
    [InlineData("https://hitomi.la/manga/a-b-c-42.html?x=1", 42)]
    [InlineData("https://hitomi.la/tag/female%3Aahegao-all.html", null)]
    [InlineData("https://hitomi.la/", null)]
    public void GalleryIdComesFromTheUrl(string url, int? expected)
    {
        Assert.Equal(expected, HitomiClient.GetGalleryId(url));
    }

    [Fact]
    public void ImageIdIsLastCharThenTwoBeforeAsHex()
    {
        // "...5e0" -> "0" + "5e" = 0x05e
        Assert.Equal(94, HitomiClient.ImageIdFromHash(Hash));
    }

    [Fact]
    public void GgParsesCaseRunsDefaultAndPrefix()
    {
        var gg = HitomiGg.Parse(GgJs);

        Assert.Equal(0, gg.DefaultOffset);
        Assert.Equal("1798081201", gg.PathPrefix);
        Assert.Equal(1, gg.Offset(94));
        Assert.Equal(1, gg.Offset(1661));
        Assert.Equal(0, gg.Offset(95));
    }

    [Fact]
    public void GgParsesMultipleRunsAndIfForms()
    {
        var gg = HitomiGg.Parse("""
                                var o = 2;
                                switch (g) { case 1: case 2: o = 0; break; case 3: o = 1; break; }
                                if (g === 7) { o = 3; }
                                b: '123/'
                                """);

        Assert.Equal(2, gg.DefaultOffset);
        Assert.Equal(0, gg.Offset(1));
        Assert.Equal(0, gg.Offset(2));
        Assert.Equal(1, gg.Offset(3));
        Assert.Equal(3, gg.Offset(7));
        Assert.Equal(2, gg.Offset(8));
    }

    [Fact]
    public void GgWithoutPrefixFails()
    {
        Assert.Throws<FormatException>(() => HitomiGg.Parse("var o = 0;"));
    }

    [Fact]
    public void ImageAndThumbnailUrlsFollowCommonJs()
    {
        var gg = HitomiGg.Parse(GgJs);
        const string domain = HitomiClient.DefaultCdnDomain;

        Assert.Equal($"https://w2.{domain}/1798081201/94/{Hash}.webp",
            HitomiClient.GetImageUrl(domain, gg, Hash, HitomiImageFormat.Webp));
        Assert.Equal($"https://a2.{domain}/1798081201/94/{Hash}.avif",
            HitomiClient.GetImageUrl(domain, gg, Hash, HitomiImageFormat.Avif));
        Assert.Equal($"https://btn.{domain}/avifsmalltn/0/5e/{Hash}.avif",
            HitomiClient.GetThumbnailUrl(domain, gg, Hash));

        var unrouted = Hash[..^1] + "1"; // id 0x15e, not in the table
        Assert.Equal($"https://w1.{domain}/1798081201/350/{unrouted}.webp",
            HitomiClient.GetImageUrl(domain, gg, unrouted, HitomiImageFormat.Webp));
    }

    [Fact]
    public void CdnDomainComesFromCommonJs()
    {
        Assert.Equal("gold-usergeneratedcontent.net",
            HitomiClient.ParseCdnDomain("var loading_timer;\nconst domain2 = 'gold-usergeneratedcontent.net';"));
        Assert.Null(HitomiClient.ParseCdnDomain("var domain = 'ltn.hitomi.la';"));
    }

    [Fact]
    public void GalleryParsesLooseTypes()
    {
        var gallery = HitomiClient.ParseGallery("""
            var galleryinfo = {"id":"4427225","title":"Title","japanese_title":null,"type":"doujinshi",
            "language":"japanese","date":"2016-11-26 18:46:00-06",
            "tags":[{"tag":"ahegao","female":"1","male":""},{"tag":"shota","female":"","male":1},{"tag":"full color"}],
            "artists":[{"artist":"someone","url":"/artist/someone-all.html"}],"groups":null,
            "parodys":[{"parody":"original"}],"characters":[],
            "files":[{"hash":"abc","name":"01.jpg","width":10,"height":20,"hasavif":1,"haswebp":0}]}
            """);

        Assert.Equal(4427225, gallery.Id);
        Assert.Equal(["female:ahegao", "male:shota", "full color"], gallery.Tags!.Select(t => t.ToString()));
        Assert.Equal("someone", gallery.Artists![0].Name);
        Assert.Null(gallery.Groups);
        Assert.True(gallery.Files[0].HasAvif);
        Assert.False(gallery.Files[0].HasWebp);
        Assert.Equal(new DateTimeOffset(2016, 11, 26, 18, 46, 0, TimeSpan.FromHours(-6)), gallery.UploadDate);
    }

    [Fact]
    public void GalleryWithoutJsonFails()
    {
        Assert.Throws<FormatException>(() => HitomiClient.ParseGallery("404 Not Found"));
    }

    [Fact]
    public void PagesAreNumberedWithTheirUrlExtension()
    {
        Assert.Equal("001.webp", HitomiParser.GetPageFilename(0, 20, $"https://w1.x/1/2/{Hash}.webp"));
        Assert.Equal("1000.webp", HitomiParser.GetPageFilename(999, 1000, $"https://w1.x/1/2/{Hash}.webp"));
    }

    [Fact]
    public void ComicInfoHoldsTheMetadata()
    {
        var gallery = HitomiClient.ParseGallery("""
            var galleryinfo = {"id":5,"title":"Title","japanese_title":"タイトル","type":"manga","language":"english",
            "date":"2020-01-02 03:04:05-05","tags":[{"tag":"glasses","female":"1"}],"artists":[{"artist":"a"}],
            "groups":[{"group":"g"}],"parodys":[{"parody":"p"}],"characters":[{"character":"c"}],
            "files":[{"hash":"h1","name":"1.jpg","width":100,"height":200},{"hash":"h2","name":"2.jpg"}]}
            """);

        var root = XDocument.Parse(HitomiParser.BuildComicInfo(gallery)).Root!;
        string? Value(string name) => root.Element(name)?.Value;

        Assert.Equal("Title", Value("Title"));
        Assert.Equal("2020", Value("Year"));
        Assert.Equal("a", Value("Writer"));
        Assert.Equal("female:glasses", Value("Tags"));
        Assert.Equal("https://hitomi.la/galleries/5.html", Value("Web"));
        Assert.Equal("2", Value("PageCount"));
        Assert.Equal("en", Value("LanguageISO"));
        Assert.Equal("YesAndRightToLeft", Value("Manga"));
        Assert.Equal("g", Value("Teams"));
        Assert.Equal("p", Value("SeriesGroup"));
        Assert.Equal("タイトル", Value("LocalizedSeries"));
        var pages = root.Element("Pages")!.Elements().ToList();
        Assert.Equal("FrontCover", pages[0].Attribute("Type")?.Value);
        Assert.Equal("200", pages[0].Attribute("ImageHeight")?.Value);
        Assert.Null(pages[1].Attribute("ImageWidth"));
    }

    [Theory]
    [InlineData("https://w1.gold-usergeneratedcontent.net/1/2/x.webp", true)]
    [InlineData("https://ltn.gold-usergeneratedcontent.net/gg.js", true)]
    [InlineData("https://hitomi.la/reader/1.html", false)]
    [InlineData("https://evilgold-usergeneratedcontent.net/x", false)]
    public void LinkRuleSendsTheHitomiReferer(string url, bool matches)
    {
        var rule = new HitomiLinkRule();
        Assert.Equal(matches, rule.Matches(url));
        if (matches)
        {
            Assert.Equal("https://hitomi.la/", rule.Resolve(url).Referer);
        }
    }
}
