using NicheImageRipper.Sdk.Configuration;

namespace NicheImageRipper.Sdk.Tests;

public class PostDownloadActionOverrideTest
{
    private static PostDownloadAction Global(bool removeDuplicates, bool runScript) => new()
    {
        FileLevel = new PostDownloadActionFileLevel { RemoveDuplicates = removeDuplicates },
        DirectoryLevel = new PostDownloadActionDirectoryLevel { RunPostProcessScript = runScript },
    };

    private static GeneralConfig ConfigWith(SettingsOverride? overrides) => new()
    {
        Sites = new Dictionary<string, SiteConfig>(StringComparer.OrdinalIgnoreCase)
        {
            ["site"] = new SiteConfig { Overrides = overrides },
        },
    };

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void SiteWithoutOverridesUsesGlobal(bool removeDuplicates, bool runScript)
    {
        var config = ConfigWith(null);

        var actions = config.GetPostDownloadAction("site", Global(removeDuplicates, runScript));

        Assert.Equal(removeDuplicates, actions.FileLevel.RemoveDuplicates);
        Assert.Equal(runScript, actions.DirectoryLevel.RunPostProcessScript);
    }

    [Fact]
    public void UnknownSiteUsesGlobal()
    {
        var config = ConfigWith(new SettingsOverride { RemoveDuplicates = false });

        var actions = config.GetPostDownloadAction("other", Global(true, true));

        Assert.True(actions.FileLevel.RemoveDuplicates);
        Assert.True(actions.DirectoryLevel.RunPostProcessScript);
    }

    [Fact]
    public void NullOverrideFieldsFallBackToGlobal()
    {
        var config = ConfigWith(new SettingsOverride());

        var actions = config.GetPostDownloadAction("site", Global(true, false));

        Assert.True(actions.FileLevel.RemoveDuplicates);
        Assert.False(actions.DirectoryLevel.RunPostProcessScript);
    }

    [Fact]
    public void OverridesReplaceGlobalWithoutMutatingIt()
    {
        var config = ConfigWith(new SettingsOverride { RemoveDuplicates = false, RunPostProcessScript = true });
        var global = Global(true, false);

        var actions = config.GetPostDownloadAction("site", global);

        Assert.False(actions.FileLevel.RemoveDuplicates);
        Assert.True(actions.DirectoryLevel.RunPostProcessScript);
        Assert.True(global.FileLevel.RemoveDuplicates);
        Assert.False(global.DirectoryLevel.RunPostProcessScript);
    }
}
