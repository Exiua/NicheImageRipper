using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using NicheImageRipper.Sdk.Common.ExtensionMethods;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.SiteParsing;
using WebDriver = NicheImageRipper.Sdk.Driver.WebDriver;

namespace NicheImageRipper.SiteModules.Modules.Artstation;

public class ArtstationParser : HtmlParser, IUpdatableHtmlParser
{
    private const string ItemKeyPrefix = "project:";

    public static string ParserName => "artstation";
    public static string[] SupportedUrls { get; } = ["https://www.artstation.com/"];

    // Projects are only added, so by default projects ripped before aren't fetched again. A full diff fetches every
    // project to also catch assets added to an existing project
    public static GalleryUpdateStrategy DefaultUpdateStrategy => GalleryUpdateStrategy.NewItemsOnly;

    public static GalleryUpdateStrategy[] SupportedUpdateStrategies =>
        [GalleryUpdateStrategy.NewItemsOnly, GalleryUpdateStrategy.FullDiff];

    // Projects are listed newest first
    public NewItemPlacement NewItemPlacement => NewItemPlacement.Start;
    public GalleryUpdateContext? UpdateContext { get; set; }

    /// <summary>Item keys of the links the last parse returned, by URL.</summary>
    private readonly Dictionary<string, string> _itemKeys = [];

    /// <summary>
    ///     Assets are keyed by project and asset id (<c>project:{hashId}/{assetId}</c>), as their URLs vary in CDN host
    ///     and carry a timestamp query.
    /// </summary>
    public string GetItemKey(FileLink link) => _itemKeys.GetValueOrDefault(link.Url, link.Url);

    /// <summary>Projects with assets among the items already ripped, on a NewItemsOnly update.</summary>
    private HashSet<string> GetProjectsToSkip()
    {
        var projects = new HashSet<string>();
        if (UpdateContext is not { Strategy: GalleryUpdateStrategy.NewItemsOnly } context)
        {
            return projects;
        }

        foreach (var key in context.KnownItemKeys)
        {
            var separator = key.LastIndexOf('/');
            if (key.StartsWith(ItemKeyPrefix, StringComparison.Ordinal) && separator > ItemKeyPrefix.Length)
            {
                projects.Add(key[ItemKeyPrefix.Length..separator]);
            }
        }

        return projects;
    }

    public ArtstationParser(WebDriver driver, Dictionary<string, string> requestHeaders,
                            FilenameScheme filenameScheme = Sdk.Enums.FilenameScheme.Original) : base(driver,
        requestHeaders, filenameScheme)
    {
    }

    // TODO: Fix this
    /// <summary>
    ///     Parses  the HTML for artstation.com and extracts the relevant information necessary for downloading images from the site
    /// </summary>
    /// <returns>A RipInfo object containing the image links and the directory name</returns>
    public override async Task<RipInfo> Parse(CancellationToken cancellationToken = default)
    {
        var soup = await Soupify(cancellationToken: cancellationToken);
        var dirName = soup.SelectSingleNodeOrThrow("//h1[@class='artist-name']").InnerText;
        var username = CurrentUrl.Split("/")[3];
        var cacheScript =
            soup.SelectSingleNodeOrThrow("//div[@class='wrapper-main']").SelectNodesOrThrow(".//script")[1].InnerText;

        #region Id Extraction

        var start = cacheScript.IndexOf("quick.json", StringComparison.Ordinal);
        var end = cacheScript.LastIndexOf(");", StringComparison.Ordinal);
        var jsonData = cacheScript[(start + 14)..(end - 1)].Replace("\n", "").Replace('\"', '"');
        var json = JsonSerializer.Deserialize<UserData>(jsonData)!;
        var userId = json.Id;
        var userName = json.FullName;

        #endregion

        #region Get Posts

        var total = 1;
        var pageCount = 1;
        var firstIter = true;
        var posts = new List<string>();
        var client = RateLimitingHandler.CreateClient();
        while (total > 0)
        {
            Logger.Information("Page {PageCount} of {Total}", pageCount, total);
            var url = $"https://www.artstation.com/users/{username}/projects.json?page={pageCount}";
            Logger.Debug("Requesting {Url}", url);
            var response = await client.GetAsync(url);
            var responseData = await response.Content.ReadFromJsonAsync<ProjectsPage>(cancellationToken: cancellationToken);
            var data = responseData!.Data;
            foreach (var d in data)
            {
                var link = d.Permalink.Split("/")[4];
                posts.Add(link);
            }

            if (firstIter)
            {
                total = responseData.TotalCount - data.Count;
                firstIter = false;
            }
            else
            {
                total -= data.Count;
            }

            pageCount += 1;
            await Sleep(100, cancellationToken: cancellationToken);
        }

        #endregion

        #region Get Media Links

        _itemKeys.Clear();
        var projectsToSkip = GetProjectsToSkip();
        var images = new List<StringFileLinkWrapper>();
        foreach (var post in posts)
        {
            if (projectsToSkip.Contains(post))
            {
                continue;
            }

            var url = $"https://www.artstation.com/projects/{post}.json";
            HttpResponseMessage response;
            try
            {
                response = await client.GetAsync(url, cancellationToken);
            }
            catch (HttpRequestException)
            {
                await Sleep(5000, cancellationToken: cancellationToken);
                response = await client.GetAsync(url, cancellationToken);
            }

            var responseData = await response.Content.ReadFromJsonAsync<Project>(cancellationToken: cancellationToken);
            foreach (var (i, asset) in responseData!.Assets.Enumerate())
            {
                var link = FileLink.Create(asset.ImageUrl.Replace("/large/", "/4k/"), FilenameScheme);
                // Position as a fallback, in case an asset has no id
                var assetId = asset.Id != 0 ? asset.Id.ToString() : $"#{i}";
                _itemKeys.TryAdd(link.Url, $"{ItemKeyPrefix}{post}/{assetId}");
                images.Add(link);
            }
        }

        #endregion

        return await RipInfo.FromUrlListAsync(images, dirName, FilenameScheme);
    }

    private class UserData
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = null!;

        [JsonPropertyName("full_name")]
        public string FullName { get; set; } = null!;
    }

    private class ProjectsPage
    {
        [JsonPropertyName("data")]
        public List<ProjectSummary> Data { get; set; } = null!;

        [JsonPropertyName("total_count")]
        public int TotalCount { get; set; }
    }

    private class ProjectSummary
    {
        [JsonPropertyName("permalink")]
        public string Permalink { get; set; } = null!;
    }

    private class Project
    {
        [JsonPropertyName("assets")]
        public List<Asset> Assets { get; set; } = null!;
    }

    private class Asset
    {
        [JsonPropertyName("id")]
        public long Id { get; set; }

        [JsonPropertyName("image_url")]
        public string ImageUrl { get; set; } = null!;
    }
}