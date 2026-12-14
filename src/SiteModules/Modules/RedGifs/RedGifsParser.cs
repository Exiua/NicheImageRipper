using System.Net.Http.Json;
using System.Text.Json.Serialization;
using NicheImageRipper.Sdk.Common.ExtensionMethods;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.SiteParsing;
using NicheImageRipper.Sdk.TokenManagement;
using WebDriver = NicheImageRipper.Sdk.Driver.WebDriver;

namespace NicheImageRipper.SiteModules.Modules.RedGifs;

public class RedGifsParser : HtmlParser, IHtmlParser, IUpdatableHtmlParser
{
    public static string ParserName => "redgifs";
    public static string[] SupportedUrls => ["https://www.redgifs.com/"];
    
    private static readonly HttpClient Client = GenerateHttpClient();

    private const string ItemKeyPrefix = "gif:";

    // Gifs are only added, so only looking up gifs not ripped before is the default. A full diff looks up every gif
    // to also catch deleted ones
    public static GalleryUpdateStrategy DefaultUpdateStrategy => GalleryUpdateStrategy.NewItemsOnly;

    public static GalleryUpdateStrategy[] SupportedUpdateStrategies =>
        [GalleryUpdateStrategy.NewItemsOnly, GalleryUpdateStrategy.FullDiff];

    // The user page lists the newest gifs first
    public NewItemPlacement NewItemPlacement => NewItemPlacement.Start;
    public GalleryUpdateContext? UpdateContext { get; set; }

    /// <summary>Item keys of the links the last parse returned, by URL.</summary>
    private readonly Dictionary<string, string> _itemKeys = [];

    /// <summary>
    ///     Gifs are keyed by their id (<c>gif:{id}</c>), so an update rip can skip looking up gifs it already ripped,
    ///     and a gif stays the same item if its media URL changes.
    /// </summary>
    public string GetItemKey(FileLink link) => _itemKeys.GetValueOrDefault(link.Url, link.Url);

    public RedGifsParser(WebDriver driver, Dictionary<string, string> requestHeaders,
                         FilenameScheme filenameScheme = FilenameScheme.Original) : base(driver, requestHeaders,
        IHtmlParser.GetFilenameScheme<RedGifsParser>(filenameScheme))
    {
    }

    /// <summary>
    ///     Parses  the HTML for redgifs.com and extracts the relevant information necessary for downloading images from the site
    /// </summary>
    /// <returns>A RipInfo object containing the image links and the directory name</returns>
    public override async Task<RipInfo> Parse(CancellationToken cancellationToken = default)
    {
        await Sleep(3000, cancellationToken: cancellationToken);
        const string baseRequest = "https://api.redgifs.com/v2/gifs?ids=";
        await LazyLoad(scrollBy: true, increment: LazyLoadArgs.FineIncrement, cancellationToken: cancellationToken);
        var soup = await Soupify(cancellationToken: cancellationToken);
        var dirName = soup.SelectSingleNodeOrThrow("//h1[@class='userName']").InnerText;
        var images = new List<StringFileLinkWrapper>();
        var posts = soup.SelectSingleNodeOrThrow("//div[@class='tileFeed']").SelectNodesOrThrow("./a[@href]")
                        .GetHrefs();
        var ids = posts.Select(post => post.Split("/")[^1].Split("#")[0]).ToList();
        _itemKeys.Clear();
        if (UpdateContext is { Strategy: GalleryUpdateStrategy.NewItemsOnly } context)
        {
            ids = ids.Where(id => !context.IsKnown(FormatItemKey(id))).ToList();
            Logger.Information("{Count} gifs not ripped before", ids.Count);
        }

        var idChunks = ids.Chunk(100);
        var token = await TokenManager.Instance.GetOrGenerate(ParserName, GenerateRedgifsToken, ct: cancellationToken);
        RequestHeaders["Authorization"] = $"Bearer {token.Value}";
        foreach (var chunk in idChunks)
        {
            var idParam = string.Join("%2C", chunk);
            var request = RequestHeaders.ToRequest(HttpMethod.Get, $"{baseRequest}{idParam}");
            var response = await Client.SendAsync(request, cancellationToken);
            var responseJson =
                (await response.Content.ReadFromJsonAsync<GifsResponse>(cancellationToken: cancellationToken))!;
            foreach (var gif in responseJson.Gifs)
            {
                images.Add(gif.Urls.Hd);
                if (gif.Id is not null)
                {
                    // Keyed by FileLink.Url, which RipInfo normalizes from the raw URL
                    _itemKeys.TryAdd(FileLink.WithDownloadResolvedFilename(gif.Urls.Hd, FilenameScheme).Url,
                        FormatItemKey(gif.Id));
                }
            }
        }

        return await RipInfo.FromUrlListAsync(images, dirName, FilenameScheme);
    }
    
    private static string FormatItemKey(string id) => $"{ItemKeyPrefix}{id.ToLowerInvariant()}";

    private static HttpClient GenerateHttpClient()
    {
        var client = RateLimitingHandler.CreateClient();
        client.DefaultRequestHeaders.Add("User-Agent", Sdk.Configuration.Config.Instance.UserAgent);
        return client;
    }

    internal static async Task<Token> GenerateRedgifsToken(CancellationToken ct)
    {
        var response = await Client.GetAsync("https://api.redgifs.com/v2/auth/temporary", ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException("Failed to get Redgifs token");
        }

        var json = (await response.Content.ReadFromJsonAsync<TokenResponse>(ct))!;
        var value = json.Token ?? throw new InvalidOperationException("Failed to get Redgifs token");
        return new Token(value, DateTime.Now + TimeSpan.FromHours(24));
    }

    private class TokenResponse
    {
        [JsonPropertyName("token")]
        public string? Token { get; set; }
    }

    private class GifsResponse
    {
        [JsonPropertyName("gifs")]
        public List<Gif> Gifs { get; set; } = null!;
    }

    private class Gif
    {
        [JsonPropertyName("id")]
        public string? Id { get; set; }

        [JsonPropertyName("urls")]
        public GifUrls Urls { get; set; } = null!;
    }

    private class GifUrls
    {
        [JsonPropertyName("hd")]
        public string Hd { get; set; } = null!;
    }
}