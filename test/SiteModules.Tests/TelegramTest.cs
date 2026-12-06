using NicheImageRipper.Sdk.Exceptions;
using NicheImageRipper.SiteModules.Modules.Telegram;
using TL;

namespace SiteModules.Tests;

public class TelegramLinkTest
{
    [Theory]
    [InlineData("https://t.me/SomeChannel", "https://t.me/somechannel")]
    [InlineData("https://t.me/somechannel/123", "https://t.me/somechannel/123")]
    [InlineData("https://t.me/s/somechannel", "https://t.me/somechannel")]
    [InlineData("https://t.me/somechannel/5/123", "https://t.me/somechannel/123")]
    [InlineData("https://telegram.me/somechannel?single", "https://t.me/somechannel")]
    [InlineData("http://www.t.me/c/1234567890/42?thread=7", "https://t.me/c/1234567890/42")]
    [InlineData("https://t.me/c/1234567890", "https://t.me/c/1234567890")]
    [InlineData("https://t.me/?group=987&post=3", "https://t.me/?group=987&post=3")]
    [InlineData("https://t.me/?chat=My%20Group%20%26%20Co", "https://t.me/?chat=My%20Group%20%26%20Co")]
    public void ParsesAndCanonicalizes(string url, string expected)
    {
        Assert.True(TelegramLink.TryParse(url, out var link));
        Assert.Equal(expected, link.ToString());
        Assert.Equal(expected, TelegramParser.NormalizeUrl(url));
    }

    [Theory]
    [InlineData("https://t.me/+AbCdEf123")]
    [InlineData("https://t.me/joinchat/AbCdEf123")]
    [InlineData("https://t.me/addstickers/pack")]
    [InlineData("https://t.me/c/notanid")]
    [InlineData("https://t.me/somechannel/abc")]
    [InlineData("https://t.me/somechannel/1/2/3")]
    [InlineData("https://t.me/")]
    [InlineData("https://example.com/somechannel")]
    public void RejectsNonChatLinks(string url)
    {
        Assert.False(TelegramLink.TryParse(url, out _));
    }

    [Fact]
    public void TitleRoundTrips()
    {
        var link = TelegramLink.ForTitle("  Ünïcode & spaces / slashes ");
        Assert.True(TelegramLink.TryParse(link.ToString(), out var parsed));
        Assert.Equal(TelegramChatKind.Title, parsed.Kind);
        Assert.Equal("Ünïcode & spaces / slashes", parsed.Chat);
    }

    [Fact]
    public void ChatIdLinksDependOnChatType()
    {
        Assert.Equal("https://t.me/c/55", TelegramLink.ForChat(new Channel { id = 55, title = "x" }).ToString());
        Assert.Equal("https://t.me/?group=66", TelegramLink.ForChat(new Chat { id = 66, title = "y" }).ToString());
    }
}

public class TelegramInputExpanderTest
{
    private readonly TelegramInputExpander _expander = new();

    [Fact]
    public void PlainWordsAreOneTitle()
    {
        Assert.Equal(["https://t.me/?chat=My%20Cool%20Group"], _expander.TryExpand("telegram My Cool  Group"));
    }

    [Fact]
    public void QuotesUsernamesLinksAndIdsSplitChats()
    {
        var urls = _expander.TryExpand(
            "TELEGRAM \"Group A\" first words @SomeChannel more https://t.me/c/123/4 -1001234567890 \"Group B");

        Assert.Equal([
            "https://t.me/?chat=Group%20A",
            "https://t.me/?chat=first%20words",
            "https://t.me/somechannel",
            "https://t.me/?chat=more",
            "https://t.me/c/123/4",
            "https://t.me/c/1234567890",
            "https://t.me/?chat=Group%20B",
        ], urls);
    }

    [Fact]
    public void InvalidReferencesAreSkipped()
    {
        Assert.Equal(["https://t.me/?chat=x"], _expander.TryExpand("telegram https://t.me/+invite @ab x"));
    }

    [Fact]
    public void MissingArgumentQueuesNothing()
    {
        Assert.Empty(_expander.TryExpand("telegram")!);
    }

    [Theory]
    [InlineData("https://t.me/somechannel")]
    [InlineData("telegrams are fun")]
    [InlineData("\"telegram\" x")]
    public void OtherInputIsNotExpanded(string input)
    {
        Assert.Null(_expander.TryExpand(input));
    }
}

public class TelegramChatMatcherTest
{
    private static readonly ChatBase[] Chats =
    [
        new Channel { id = 1, title = "Cats Daily" },
        new Channel { id = 2, title = "Cats Weekly" },
        new Chat { id = 3, title = "Dog Group" },
        new Channel { id = 4, title = "cats" },
    ];

    [Fact]
    public void ExactTitleWinsIgnoringCase()
    {
        Assert.Equal(4, TelegramChatMatcher.Match("CATS", Chats).ID);
    }

    [Fact]
    public void UniqueSubstringMatches()
    {
        Assert.Equal(3, TelegramChatMatcher.Match("dog", Chats).ID);
    }

    [Fact]
    public void AmbiguousTitleListsCandidates()
    {
        var e = Assert.Throws<RipperException>(() => TelegramChatMatcher.Match("cats d", [..Chats, new Channel
        {
            id = 5, title = "Cats Daily Extra",
        }]));
        Assert.Contains("https://t.me/c/1", e.Message);
        Assert.Contains("https://t.me/c/5", e.Message);
    }

    [Fact]
    public void NoMatchThrows()
    {
        Assert.Throws<RipperException>(() => TelegramChatMatcher.Match("birds", Chats));
    }
}

/// <summary>Core's normalization and site lookup for Telegram URLs, with SiteModules loaded.</summary>
public class TelegramRoutingTest
{
    [Theory]
    [InlineData("https://telegram.me/s/SomeChannel/12?single", "https://t.me/somechannel/12")]
    [InlineData("https://t.me/?chat=My%20Group", "https://t.me/?chat=My%20Group")]
    [InlineData("https://t.me/?group=987", "https://t.me/?group=987")]
    public void QueuedUrlsKeepTheirChatAndRouteToTheParser(string url, string expected)
    {
        var normalized = global::NicheImageRipper.Core.NicheImageRipper.NormalizeUrl(url);
        Assert.Equal(expected, normalized);

        var (site, _) = global::NicheImageRipper.Core.Utility.UrlUtility.SiteCheck(normalized, new Dictionary<string, string>());
        Assert.Equal(typeof(TelegramParser), global::NicheImageRipper.Core.SiteParsing.HtmlParserFactory.ResolveType(site));
    }
}
