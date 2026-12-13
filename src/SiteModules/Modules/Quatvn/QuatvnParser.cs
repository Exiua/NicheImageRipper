using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using HtmlAgilityPack;
using NicheImageRipper.Sdk.Common.ExtensionMethods;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.Exceptions;
using NicheImageRipper.Sdk.SiteParsing;
using OpenQA.Selenium;
using WebDriver = NicheImageRipper.Sdk.Driver.WebDriver;

namespace NicheImageRipper.SiteModules.Modules.Quatvn;
public class QuatvnParser : HtmlParser, IHtmlParser
{
    public static string ParserName => "quatvn";
    public static string[] SupportedUrls => ["https://quatvn.love/"];

    public QuatvnParser(WebDriver driver,  Dictionary<string, string> requestHeaders, FilenameScheme filenameScheme = FilenameScheme.Original) : base(driver,  requestHeaders, IHtmlParser.GetFilenameScheme<QuatvnParser>(filenameScheme))
    {
    }

    /// <summary>
    ///     Parses the HTML for quatvn.love and extracts the relevant information necessary for downloading images from the site
    /// </summary>
    /// <returns>A RipInfo object containing the image links and the directory name</returns>
    public override async Task<RipInfo> Parse(CancellationToken cancellationToken = default)
    {
        HtmlNode soup = null!;
        var maxAttempts = Config.GetMaxAttempts();
        for (var i = 0; i < maxAttempts; i++)
        {
            var startTime = DateTime.Now;
            soup = await Soupify(xpath: "//div[@class='fp-playlist']|//div[@class='fp-player']|//ul[@role='tablist']", xpathTimeout: 120, cancellationToken: cancellationToken);
            var endTime = DateTime.Now;
            if (endTime - startTime < TimeSpan.FromSeconds(120))
            {
                break;
            }

            var gallery = Driver.TryFindElement(By.XPath("//div[@id='content']//div[@class='g1-content-narrow g1-typography-xl entry-content']//figure[@class='mace-gallery-teaser']"));
            if (gallery is not null)
            {
                break;
            }

            Logger.Debug("Unable to find playlist or tablist, refreshing page");
            if (i == maxAttempts - 1)
            {
                throw new RipperException("Failed to load page");
            }

            Driver.Refresh();
        }

        var dirName = soup.SelectSingleNodeOrThrow("//h1[@class='g1-mega g1-mega-1st entry-title']").InnerText;
        var images = new List<StringFileLinkWrapper>();
        var tablist = soup.SelectSingleNode("//ul[@role='tablist']");
        if (tablist is not null)
        {
            Logger.Debug("Parsing tabbed content");
            var tabs = tablist.SelectNodesOrThrow("./li");
            var numTabs = tabs.Count;
            var baseTabId = tablist.ParentNode!.GetAttributeValue("id");
            Logger.Debug("Found {NumTabs} tabs", numTabs);
            for (var i = 0; i < numTabs; i++)
            {
                Logger.Debug("Parsing tab {TabNum}", i);
                var videoTab = soup.SelectSingleNodeOrThrow($"//div[@id='{baseTabId}-{i}']/div");
                var videoData = videoTab.GetAttributeValue("data-item");
                videoData = WebUtility.HtmlDecode(videoData);
                var videoList = JsonSerializer.Deserialize<PlayerItem>(videoData)!.Sources;
                var videos = videoList.Select(entry => entry.Src);
                images.AddRange(videos.Select(vid => (StringFileLinkWrapper)vid));
                if (i != numTabs - 1)
                {
                    var closeBtn = Driver.TryFindElement(By.XPath("//button[@class='close-btn']"));
                    closeBtn?.Click();
                    var nextTab = Driver.FindElement(By.XPath($"//li[@tabindex='{i}']"));
                    nextTab.Click();
                    soup = await Soupify(cancellationToken: cancellationToken);
                }
            }
        }
        else
        {
            Logger.Debug("Parsing non-tabbed content");
            var container = soup.SelectSingleNodeOrThrow("//div[@id='content']//div[@class='g1-content-narrow g1-typography-xl entry-content']");
            var gallery = container.SelectSingleNode(".//figure[@class='mace-gallery-teaser']");
            if (gallery is not null)
            {
                Logger.Debug("Parsing gallery");
                var imageData = gallery.GetAttributeValue("data-g1-gallery");
                imageData = WebUtility.HtmlDecode(imageData);
                var imageList = JsonSerializer.Deserialize<List<GalleryImage>>(imageData)!;
                var imgs = imageList.Select(entry => entry.Full);
                images.AddRange(imgs.Select(img => (StringFileLinkWrapper)img));
            }

            var videoPlaylist = container.SelectSingleNode("//div[@class='fp-playlist']");
            if (videoPlaylist is not null)
            {
                Logger.Debug("Parsing video playlist");
                var videos = videoPlaylist.SelectNodesOrThrow("./a").Select(a => a.GetHref()).ToStringFileLinks();
                images.AddRange(videos);
            }
            else
            {
                var player = container.SelectSingleNode("//div[@class='fp-player']");
                if (player is not null)
                {
                    var playerContainer = player.ParentNode!;
                    var dataItem = playerContainer.GetAttributeValue("data-item");
                    dataItem = WebUtility.HtmlDecode(dataItem);
                    var videoData = JsonSerializer.Deserialize<PlayerItem>(dataItem)!.Sources;
                    var videos = videoData.Select(entry => entry.Src).ToStringFileLinks();
                    images.AddRange(videos);
                }
            }
        }

        CleanTabs("quatvn.love");
        return await RipInfo.FromUrlListAsync(images, dirName, FilenameScheme);
    }

    private class PlayerItem
    {
        [JsonPropertyName("sources")]
        public List<VideoSource> Sources { get; set; } = null!;
    }

    private class VideoSource
    {
        [JsonPropertyName("src")]
        public string Src { get; set; } = null!;
    }

    private class GalleryImage
    {
        [JsonPropertyName("full")]
        public string Full { get; set; } = null!;
    }
}