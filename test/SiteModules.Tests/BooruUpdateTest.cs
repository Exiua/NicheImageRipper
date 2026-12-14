using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.SiteModules.Modules.Booru;

namespace SiteModules.Tests;

public class BooruUpdateTest
{
    [Theory]
    [InlineData(typeof(DanbooruParser))]
    [InlineData(typeof(GelbooruParser))]
    [InlineData(typeof(Rule34Parser))]
    [InlineData(typeof(YandeParser))]
    [InlineData(typeof(E621Parser))]
    [InlineData(typeof(AllBooruParser))]
    public void EveryBooruIsUpdatable(Type parserType)
    {
        var support = GalleryUpdateSupport.For(parserType);

        Assert.NotNull(support);
        Assert.Equal(GalleryUpdateStrategy.NewItemsOnly, support.Default);
        Assert.Contains(GalleryUpdateStrategy.FullDiff, support.Supported);
    }

    [Fact]
    public void KeysAreQualifiedByBooru()
    {
        Assert.Equal("danbooru:123", BooruParser.GetItemKey(Booru.Danbooru, "123"));
        Assert.NotEqual(BooruParser.GetItemKey(Booru.Danbooru, "123"), BooruParser.GetItemKey(Booru.E621, "123"));
    }

    [Theory]
    [InlineData("tags=cat+dog", false)]
    [InlineData("tags=cat+order:score", true)]
    [InlineData("tags=cat+Order:Score", true)]
    [InlineData("tags=cat+sort:score:desc", true)]
    [InlineData("tags=sorting_hat", false)]
    public void CustomOrderTagsDisableStoppingEarly(string tags, bool expected)
    {
        Assert.Equal(expected, BooruParser.HasCustomOrder(tags));
    }
}
