using FantiaApiClient;
using FantiaApiClient.Models;
using NicheImageRipper.Sdk.Configuration;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.Exceptions;
using NicheImageRipper.Sdk.SiteParsing;
using NicheImageRipper.Sdk.Utility;
using WebDriver = NicheImageRipper.Sdk.Driver.WebDriver;

namespace NicheImageRipper.SiteModules.Modules.Fantia;

public class FantiaParser : HtmlParser, IHtmlParser, IUpdatableHtmlParser, ICustomSettingsHtmlParser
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

    /// <summary>Item keys of the links the last parse returned, by URL.</summary>
    private readonly Dictionary<string, string> _itemKeys = [];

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
        var (sessionId, loginSecureId) = ReadCookies(Config.GetSiteConfig(ParserName)?.Cookies ?? []);
        if (sessionId is null)
        {
            throw new MissingCookieException(SessionCookie, ParserName);
        }

        // File downloads (download_uri) go through fantia.jp and need the login
        RequestHeaders[RequestHeaderKeys.Cookie] = BuildCookieHeader(sessionId, loginSecureId);

        _itemKeys.Clear();
        var settings = SiteSettings.Read<FantiaSettings>(ParserName);
        using var client = new FantiaClient(sessionId, loginSecureId, maxBackoff: Config.GetMaxBackoff(ParserName),
            requestInterval: settings.RequestInterval);
        var images = new List<StringFileLinkWrapper>();
        string dirName;

        if (FantiaClient.TryParsePostId(CurrentUrl, out var postId))
        {
            var post = await client.GetPost(postId, cancellationToken);
            dirName = $"{GetFanclubName(post.Fanclub, post.Fanclub?.Id ?? 0)} - {post.Title ?? postId.ToString()}";
            AddPostFiles(post, images);
        }
        else if (FantiaClient.TryParseFanclubId(CurrentUrl, out var fanclubId))
        {
            var fanclub = await client.GetFanclub(fanclubId, cancellationToken);
            dirName = GetFanclubName(fanclub, fanclubId);
            await AddFanclubFiles(client, fanclubId, images, cancellationToken);
        }
        else
        {
            throw new RipperException($"Unsupported Fantia URL: {CurrentUrl}");
        }

        return await RipInfo.FromUrlListAsync(images, dirName, FilenameScheme);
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

    /// <summary>Adds the files of every content of <paramref name="post"/> the user can see.</summary>
    /// <returns>The number of files added and how many of them were ripped before</returns>
    private (int Files, int Known) AddPostFiles(Post post, List<StringFileLinkWrapper> images)
    {
        var files = 0;
        var known = 0;

        void Add(FileLink link, string key)
        {
            if (!_itemKeys.TryAdd(link.Url, key))
            {
                return; // dedupe
            }

            files++;
            if (UpdateContext?.IsKnown(key) == true)
            {
                known++;
            }

            images.Add(link);
        }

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
                            Add(FileLink.WithFilename(url, GetUrlFilename(url), FilenameScheme), GetPhotoKey(photo.Id));
                        }
                    }

                    break;
                case PostContentCategory.File when content.DownloadUri is not null:
                    var fileUrl = FantiaClient.ToAbsoluteUrl(content.DownloadUri);
                    var filename = content.Filename ?? GetUrlFilename(fileUrl);
                    Add(FileLink.WithFilename(fileUrl, filename, FilenameScheme), GetContentKey(content.Id));
                    break;
                case PostContentCategory.Blog:
                    foreach (var imageUrl in BlogDelta.Parse(content.Comment)?.GetImageUrls() ?? [])
                    {
                        var url = FantiaClient.ToAbsoluteUrl(imageUrl);
                        Add(FileLink.WithFilename(url, GetUrlFilename(url), FilenameScheme),
                            $"blog:{url.Split('?')[0]}");
                    }

                    break;
                case PostContentCategory.Embed when !string.IsNullOrWhiteSpace(content.EmbedUrl):
                    Add(FileLink.Create($"text:{content.EmbedUrl}", FilenameScheme), $"embed:{content.Id}");
                    break;
            }
        }

        return (files, known);
    }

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
