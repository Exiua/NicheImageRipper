using NicheImageRipper.Sdk.Configuration;

namespace NicheImageRipper.SiteModules.Modules.Youtube;

/// <summary>
///     Youtube settings, read from the <c>youtube</c> site config's Custom JSON, e.g. <c>{ "IncludePosts": true }</c>.
/// </summary>
public class YoutubeSettings
{
    [SiteSetting("Include posts",
        Description = "Also download the images from a channel's posts when ripping the whole channel " +
                      "(e.g. https://www.youtube.com/@name). A /posts URL always downloads them.")]
    public bool IncludePosts { get; set; }
}
