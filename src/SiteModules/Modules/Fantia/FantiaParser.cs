using System.Net;
using FantiaApiClient;
using FantiaApiClient.Models;
using FantiaApiClient.Models.Exceptions;
using NicheImageRipper.Sdk.Configuration;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.Exceptions;
using NicheImageRipper.Sdk.SiteParsing;
using NicheImageRipper.Sdk.Utility;
using WebDriver = NicheImageRipper.Sdk.Driver.WebDriver;

namespace NicheImageRipper.SiteModules.Modules.Fantia;

/// <remarks>
///     Photo links are signed CloudFront URLs that expire about 15 minutes after the API hands them out, while parsing
///     a big fanclub can take over an hour. So the post each link came from is stored by the link's URL path (which
///     doesn't change between signings), and <see cref="UpdateLinks"/> refetches those posts for fresh links whenever
///     <see cref="FantiaExpiredLinkErrorHandler"/> reports an expired one.
/// </remarks>
public class FantiaParser : TimeSensitiveHtmlParser, IHtmlParser, IUpdatableHtmlParser, ICustomSettingsHtmlParser
{
    private const string SessionCookie = "_session_id";
    private const string LoginSecureCookie = "login_secure_id";
    private const string AgeCheckCookie = "_f_age_c_1=1";

    public static string ParserName => "fantia";
    public static string[] SupportedUrls { get; } = ["https://fantia.jp/"];
    public static Type CustomSettingsType => typeof(FantiaSettings);

    // Posts are only added, so by default parsing stops at the first post ripped before. A full diff refetches every
    // post to also catch older posts that became visible (e.g. after joining a higher plan)
    public static GalleryUpdateStrategy DefaultUpdateStrategy => GalleryUpdateStrategy.NewItemsOnly;

    public static GalleryUpdateStrategy[] SupportedUpdateStrategies =>
        [GalleryUpdateStrategy.NewItemsOnly, GalleryUpdateStrategy.FullDiff];

    // Fanclub posts are listed newest first
    public NewItemPlacement NewItemPlacement => NewItemPlacement.Start;
    public GalleryUpdateContext? UpdateContext { get; set; }

    /// <summary>Links refreshed per <see cref="UpdateLinks"/> call (plus any other links of the posts refetched).</summary>
    protected override int MaxEntriesPerBatch => 50;

    protected override string ParserKey => ParserName;

    /// <summary>Item keys of the links the last parse returned, by URL.</summary>
    private readonly Dictionary<string, string> _itemKeys = [];

    /// <summary>The post each link the last parse returned came from, by URL path (see <see cref="GetRefreshPath"/>).</summary>
    private readonly Dictionary<string, long> _postIdsByPath = [];

    /// <summary>Files are keyed by Fantia id (see <see cref="GetPhotoKey"/>), as photo URLs are signed and expire.</summary>
    public string GetItemKey(FileLink link) => _itemKeys.GetValueOrDefault(link.Url, link.Url);

    public FantiaParser(WebDriver driver, Dictionary<string, string> requestHeaders,
                        FilenameScheme filenameScheme = FilenameScheme.Original) : base(driver, requestHeaders,
        IHtmlParser.GetFilenameScheme<FantiaParser>(filenameScheme))
    {
    }

    /// <summary>
    ///     Rips a fanclub (every post) or a single post from fantia.jp through its JSON API
    /// </summary>
    /// <returns>A RipInfo object containing the file links and the directory name</returns>
    public override async Task<RipInfo> Parse(CancellationToken cancellationToken = default)
    {
        using var client = CreateClient();
        var images = new List<StringFileLinkWrapper>();
        var dirName = await ParseUrl(client, CurrentUrl, images, cancellationToken);
        StoreRefreshMap(GivenUrl);
        return await RipInfo.FromUrlListAsync(images, dirName, FilenameScheme);
    }

    /// <summary>
    ///     Refetches the posts of the links from <paramref name="start"/> on (up to <see cref="MaxEntriesPerBatch"/>
    ///     of them) and swaps in their freshly signed URLs. Every other link of those posts is refreshed as well.
    /// </summary>
    /// <remarks>Links whose post can't be found are left as they are, so they fail as usual.</remarks>
    public override async Task<List<FileLink>> UpdateLinks(List<FileLink> links, int start, string ripUrl,
                                                           CancellationToken cancellationToken = default)
    {
        using var client = CreateClient();
        var postIds = LoadRefreshMap(ripUrl);
        if (postIds is null)
        {
            // Rips saved before links could be refreshed have no map, so build it the long way once
            Logger.Warning("No saved posts to refresh the links of {Url} from; going through its posts again", ripUrl);
            await ParseUrl(client, ripUrl, [], cancellationToken);
            StoreRefreshMap(ripUrl);
            postIds = _postIdsByPath;
        }

        var postsToFetch = new List<long>();
        for (var i = start; i < links.Count && i < start + MaxEntriesPerBatch; i++)
        {
            if (GetRefreshPath(links[i].Url) is { } path && postIds.TryGetValue(path, out var postId) &&
                !postsToFetch.Contains(postId))
            {
                postsToFetch.Add(postId);
            }
        }

        var freshUrls = new Dictionary<string, string>();
        foreach (var postId in postsToFetch)
        {
            Post post;
            try
            {
                post = await client.GetPost(postId, cancellationToken);
            }
            catch (FantiaClientException e) when (e.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden)
            {
                Logger.Warning("Couldn't refetch post {PostId} to refresh its links: {Message}", postId, e.Message);
                continue;
            }

            foreach (var (link, _) in GetPostFiles(post))
            {
                if (GetRefreshPath(link.Url) is { } path)
                {
                    freshUrls[path] = link.Url;
                }
            }
        }

        var updated = 0;
        foreach (var link in links)
        {
            if (GetRefreshPath(link.Url) is { } path && freshUrls.TryGetValue(path, out var freshUrl) &&
                freshUrl != link.Url)
            {
                link.Url = freshUrl;
                updated++;
            }
        }

        Logger.Information("Refreshed {Count} Fantia links from {Posts} posts", updated, postsToFetch.Count);
        return links;
    }

    /// <summary>Unused: <see cref="UpdateLinks"/> refreshes links by post rather than one at a time.</summary>
    protected override Task<string> UpdateLink(string link, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Fantia links are refreshed by post in UpdateLinks");

    /// <summary>Adds the files of the post or fanclub at <paramref name="url"/> to <paramref name="images"/>.</summary>
    /// <returns>The directory name to save them to</returns>
    private async Task<string> ParseUrl(FantiaClient client, string url, List<StringFileLinkWrapper> images,
                                        CancellationToken cancellationToken)
    {
        _itemKeys.Clear();
        _postIdsByPath.Clear();
        if (FantiaClient.TryParsePostId(url, out var postId))
        {
            var post = await client.GetPost(postId, cancellationToken);
            AddPostFiles(post, images);
            return $"{GetFanclubName(post.Fanclub, post.Fanclub?.Id ?? 0)} - {post.Title ?? postId.ToString()}";
        }

        if (FantiaClient.TryParseFanclubId(url, out var fanclubId))
        {
            var fanclub = await client.GetFanclub(fanclubId, cancellationToken);
            await AddFanclubFiles(client, fanclubId, images, cancellationToken);
            return GetFanclubName(fanclub, fanclubId);
        }

        throw new RipperException($"Unsupported Fantia URL: {url}");
    }

    /// <summary>A client logged in with the site config's cookies, which file downloads are given as well.</summary>
    private FantiaClient CreateClient()
    {
        var (sessionId, loginSecureId) = ReadCookies(Config.GetSiteConfig(ParserName)?.Cookies ?? []);
        if (sessionId is null)
        {
            throw new MissingCookieException(SessionCookie, ParserName);
        }

        // File downloads (download_uri) go through fantia.jp and need the login
        RequestHeaders[RequestHeaderKeys.Cookie] = BuildCookieHeader(sessionId, loginSecureId);

        var settings = SiteSettings.Read<FantiaSettings>(ParserName);
        return new FantiaClient(sessionId, loginSecureId, maxBackoff: Config.GetMaxBackoff(ParserName),
            requestInterval: settings.RequestInterval);
    }

    private async Task AddFanclubFiles(FantiaClient client, long fanclubId, List<StringFileLinkWrapper> images,
                                       CancellationToken cancellationToken)
    {
        var newOnly = UpdateContext?.Strategy == GalleryUpdateStrategy.NewItemsOnly;
        var postCount = 0;
        await foreach (var postId in client.GetPostIds(fanclubId, cancellationToken))
        {
            var post = await client.GetPost(postId, cancellationToken);
            // The post list page can link to posts of other fanclubs (recommendations etc.)
            if (post.Fanclub is { } fanclub && fanclub.Id != fanclubId)
            {
                continue;
            }

            postCount++;
            Logger.Information("Parsing post {Count}: {PostId}", postCount, postId);
            var (files, known) = AddPostFiles(post, images);

            // Posts are newest first, so once a whole post was ripped before, the older ones were too
            if (newOnly && files > 0 && known == files)
            {
                Logger.Information("Reached posts ripped before; stopping");
                break;
            }
        }
    }

    /// <summary>Adds the files of <paramref name="post"/> the user can see.</summary>
    /// <returns>The number of files added and how many of them were ripped before</returns>
    private (int Files, int Known) AddPostFiles(Post post, List<StringFileLinkWrapper> images)
    {
        var files = 0;
        var known = 0;
        foreach (var (link, key) in GetPostFiles(post))
        {
            if (!_itemKeys.TryAdd(link.Url, key))
            {
                continue; // dedupe
            }

            if (GetRefreshPath(link.Url) is { } path)
            {
                _postIdsByPath.TryAdd(path, post.Id);
            }

            files++;
            if (UpdateContext?.IsKnown(key) == true)
            {
                known++;
            }

            images.Add(link);
        }

        return (files, known);
    }

    /// <summary>The links (and their item keys) of every content of <paramref name="post"/> the user can see.</summary>
    private IEnumerable<(FileLink Link, string Key)> GetPostFiles(Post post)
    {
        foreach (var content in post.PostContents ?? [])
        {
            if (!content.IsVisible)
            {
                continue; // not included in the user's plan
            }

            switch (content.Category)
            {
                case PostContentCategory.PhotoGallery:
                    foreach (var photo in content.PostContentPhotos ?? [])
                    {
                        if (photo.Url?.Best is { } url)
                        {
                            yield return (FileLink.WithFilename(url, GetUrlFilename(url), FilenameScheme),
                                GetPhotoKey(photo.Id));
                        }
                    }

                    break;
                case PostContentCategory.File when content.DownloadUri is not null:
                    var fileUrl = FantiaClient.ToAbsoluteUrl(content.DownloadUri);
                    var filename = content.Filename ?? GetUrlFilename(fileUrl);
                    yield return (FileLink.WithFilename(fileUrl, filename, FilenameScheme), GetContentKey(content.Id));
                    break;
                case PostContentCategory.Blog:
                    foreach (var imageUrl in BlogDelta.Parse(content.Comment)?.GetImageUrls() ?? [])
                    {
                        var url = FantiaClient.ToAbsoluteUrl(imageUrl);
                        yield return (FileLink.WithFilename(url, GetUrlFilename(url), FilenameScheme),
                            $"blog:{url.Split('?')[0]}");
                    }

                    break;
                case PostContentCategory.Embed when !string.IsNullOrWhiteSpace(content.EmbedUrl):
                    yield return (FileLink.Create($"text:{content.EmbedUrl}", FilenameScheme), $"embed:{content.Id}");
                    break;
            }
        }
    }

    /// <summary>Stores the posts of the last parse's links for <see cref="UpdateLinks"/>, as "postId path" lines.</summary>
    private void StoreRefreshMap(string ripUrl) =>
        TimeSensitiveParserStateManager.StoreLinks(ParserKey, ripUrl,
            _postIdsByPath.Select(entry => $"{entry.Value} {entry.Key}").ToList());

    private Dictionary<string, long>? LoadRefreshMap(string ripUrl)
    {
        var entries = TimeSensitiveParserStateManager.GetLinks(ParserKey, ripUrl);
        if (entries is null)
        {
            return null;
        }

        var map = new Dictionary<string, long>();
        foreach (var entry in entries)
        {
            var parts = entry.Split(' ', 2);
            if (parts.Length == 2 && long.TryParse(parts[0], out var postId))
            {
                map.TryAdd(parts[1], postId);
            }
        }

        return map;
    }

    /// <summary>
    ///     A link's URL without its query, which stays the same when Fantia signs the link again. Null for links that
    ///     aren't web URLs (e.g. <c>text:</c> embeds).
    /// </summary>
    public static string? GetRefreshPath(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
            ? uri.GetLeftPart(UriPartial.Path)
            : null;

    public static string GetPhotoKey(long photoId) => $"photo:{photoId}";

    public static string GetContentKey(long contentId) => $"content:{contentId}";

    private static string GetFanclubName(Fanclub? fanclub, long fanclubId) =>
        fanclub?.FanclubNameOrCreatorName ?? fanclub?.Name ?? $"fantia_{fanclubId}";

    private static string GetUrlFilename(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) ? Path.GetFileName(uri.AbsolutePath) : url.Split('?')[0];

    /// <summary>
    ///     Reads the session cookies from the site config. Entries can be bare values (the first is
    ///     <c>_session_id</c>, the second <c>login_secure_id</c>) or <c>name=value</c> pairs, including a whole pasted
    ///     cookie header.
    /// </summary>
    public static (string? SessionId, string? LoginSecureId) ReadCookies(IEnumerable<string> entries)
    {
        string? sessionId = null;
        string? loginSecureId = null;
        var bare = new List<string>();
        foreach (var part in entries.SelectMany(entry =>
                     entry.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)))
        {
            var separator = part.IndexOf('=');
            if (separator < 0)
            {
                bare.Add(part);
                continue;
            }

            var value = part[(separator + 1)..].Trim();
            switch (part[..separator].Trim())
            {
                case SessionCookie:
                    sessionId = value;
                    break;
                case LoginSecureCookie:
                    loginSecureId = value;
                    break;
            }
        }

        sessionId ??= bare.ElementAtOrDefault(0);
        loginSecureId ??= bare.ElementAtOrDefault(1);
        return (string.IsNullOrEmpty(sessionId) ? null : sessionId,
            string.IsNullOrEmpty(loginSecureId) ? null : loginSecureId);
    }

    private static string BuildCookieHeader(string sessionId, string? loginSecureId) =>
        loginSecureId is null
            ? $"{SessionCookie}={sessionId}; {AgeCheckCookie}"
            : $"{SessionCookie}={sessionId}; {AgeCheckCookie}; {LoginSecureCookie}={loginSecureId}";
}
