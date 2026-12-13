

using NicheImageRipper.Sdk.Common.ExtensionMethods;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.Exceptions;
using NicheImageRipper.Sdk.SiteParsing;
using OpenQA.Selenium;
using WebDriver = NicheImageRipper.Sdk.Driver.WebDriver;

namespace NicheImageRipper.SiteModules.Modules.XxxTube;
public class XxxTubeParser : HtmlParser, IHtmlParser
{
    public static string ParserName => "x-x-x";
    public static string[] SupportedUrls => ["https://x-x-x.tube/"];

    public XxxTubeParser(WebDriver driver,  Dictionary<string, string> requestHeaders, FilenameScheme filenameScheme = Sdk.Enums.FilenameScheme.Original) : base(driver,  requestHeaders, IHtmlParser.GetFilenameScheme<XxxTubeParser>(filenameScheme))
    {
    }

    /// <summary>
    ///     Parses  the HTML for x-x-x.tube and extracts the relevant information necessary for downloading images from the site
    /// </summary>
    /// <returns>A RipInfo object containing the image links and the directory name</returns>
    public override async Task<RipInfo> Parse(CancellationToken cancellationToken = default)
    {
        var parts = CurrentUrl.Split("/");
        var category = parts[3];
        var id = parts[4];
        string dirName;
        var images = new List<StringFileLinkWrapper>();
        switch (category)
        {
            case "videos":
            {
                var soup = await Soupify(cancellationToken: cancellationToken);
                dirName = soup.SelectSingleNodeOrThrow("//h1[@class='video-title']").InnerText.Split(",")[0].Trim() + $" ({id})";
                await WaitForElement("//div[@class='fp-ui']", timeout: 30, cancellationToken: cancellationToken);
                while (true)
                {
                    try
                    {
                        var ui = Driver.FindElement(By.XPath("//div[@class='fp-ui']"));
                        ui.Click();
                        break;
                    }
                    catch (UnknownErrorException)
                    {
                        // Delay needed to avoid Selenium's "tried to run command without establishing a connection" error
                        await Sleep(UiSettleDelay, cancellationToken);
                        CleanTabs("x-x-x.tube");
                    }
                }

                var maxAttempts = Config.GetMaxAttempts();
                for (var i = 0; i < maxAttempts; i++)
                {
                    var element = await WaitForElement("//video", timeout: 30, cancellationToken: cancellationToken);
                    if (element is not null)
                    {
                        break;
                    }

                    if (i == maxAttempts - 1)
                    {
                        Logger.Error("Video element not found after waiting.");
                        throw new RipperException("Video element not found.");
                    }

                    await Task.Delay(UiSettleDelay, cancellationToken);
                }

                var video = Driver.FindElement(By.XPath("//video"));
                var url = video.GetAttribute("src")!;
                images.Add(url);
                break;
            }

            case "albums":
            {
                await WaitForElement("//div[@id='albumGallery']//a", timeout: 100, cancellationToken: cancellationToken);
                var lazyLoadArgs = new LazyLoadArgs()
                {
                    ScrollBy = true,
                    Increment = LazyLoadArgs.FineIncrement,
                    ScrollPauseTime = 500
                };
                var soup = await Soupify(lazyLoadArgs: lazyLoadArgs, cancellationToken: cancellationToken);
                dirName = soup.SelectSingleNodeOrThrow("//div[@class='title']").InnerText.Split(",")[0].Trim() + $" ({id})";
                var list = soup.SelectSingleNodeOrThrow("//div[@class='holder']/div[@class='list']");
                var listItems = list.SelectNodesOrThrow("./div[@class='list-item']");
                var imageCount = listItems[3].InnerText.Trim().ParseInt();
                var imgs = soup.SelectSingleNodeOrThrow("//div[@id='albumGallery']").SelectNodesOrThrow("./div").Select(div => div.SelectSingleNodeOrThrow(".//a").GetHref()).ToStringFileLinkWrapperList();
                if (imgs.Count != imageCount)
                {
                    Logger.Warning("Expected {Expected} images, but found {Found} images.", imageCount, imgs.Count);
                }

                images.AddRange(imgs);
                break;
            }

            default:
                throw new RipperException("Unknown category: " + category);
        }

        return await RipInfo.FromUrlListAsync(images, dirName, FilenameScheme);
    }
}