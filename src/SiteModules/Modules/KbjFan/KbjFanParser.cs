using HtmlAgilityPack;
using NicheImageRipper.Sdk.Common.ExtensionMethods;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.Exceptions;
using NicheImageRipper.Sdk.SiteParsing;
using OpenQA.Selenium;
using WebDriver = NicheImageRipper.Sdk.Driver.WebDriver;

namespace NicheImageRipper.SiteModules.Modules.KbjFan;
public class KbjFanParser : HtmlParser, IHtmlParser
{
    public static string ParserName => "kbjfan";
    public static string[] SupportedUrls => ["https://www.kbjfan.com/"];

    public KbjFanParser(WebDriver driver,  Dictionary<string, string> requestHeaders, FilenameScheme filenameScheme = FilenameScheme.Original) : base(driver,  requestHeaders, IHtmlParser.GetFilenameScheme<KbjFanParser>(filenameScheme))
    {
    }

    /// <summary>
    ///     Parses the HTML for kbjfan.com and extracts the relevant information necessary for downloading images from the site
    /// </summary>
    /// <returns>A RipInfo object containing the image links and the directory name</returns>
    public override async Task<RipInfo> Parse(CancellationToken cancellationToken = default)
    {
        var soup = await Soupify(cancellationToken: cancellationToken);
        var dirName = soup.SelectSingleNodeOrThrow("//h1[@class='article-title']/a").InnerText;
        var images = new List<StringFileLinkWrapper>();
        var maxAttempts = Config.GetMaxAttempts();
        for (var i = 0; i < maxAttempts; i++)
        {
            var success = await GetVideos(soup, images, cancellationToken: cancellationToken);
            if (success)
            {
                break;
            }

            if (i == maxAttempts - 1)
            {
                throw new RipperException("Unable to find any videos on the page. " + "This may be due to a change in the site's structure or a temporary issue.");
            }

            Driver.ClearCookies();
            Driver.Refresh(true);
            await Sleep(UiSettleDelay, cancellationToken: cancellationToken);
        }

        return await RipInfo.FromUrlListAsync(images, dirName, FilenameScheme);
    }

    private async Task<bool> GetVideos(HtmlNode soup, List<StringFileLinkWrapper> images, CancellationToken cancellationToken = default)
    {
        var videos = soup.SelectSingleNode("//div[contains(@class, 'featured-video-episode')]");
        if (videos is null)
        {
            Logger.Debug("Single video found, extracting video link.");
            var video = soup.SelectSingleNode("//video")?.GetSrc();
            if (video is null or "https://cdn.plyr.io/static/blank.mp4")
            {
                return false;
            }

            images.Add(video);
        }
        else
        {
            Logger.Debug("Multiple videos found, extracting all video links.");
            var index = 1;
            while (true)
            {
                var video = soup.SelectSingleNode("//video")?.GetSrc();
                if (video is null or "https://cdn.plyr.io/static/blank.mp4")
                {
                    return false;
                }

                images.Add(video);
                index++;
                var nextButton = Driver.TryFindElement(By.XPath($"//div[contains(@class, 'featured-video-episode')]/a[@data-index='{index}']"));
                if (nextButton is null)
                {
                    break;
                }

                nextButton.Click();
                soup = await Soupify(delay: 250, cancellationToken: cancellationToken);
            }
        }

        return true;
    }
}