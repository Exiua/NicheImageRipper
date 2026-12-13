using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using NicheImageRipper.Sdk.Common.ExtensionMethods;
using NicheImageRipper.Sdk.Configuration;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.Exceptions;
using NicheImageRipper.Sdk.SiteParsing;
using NicheImageRipper.Sdk.Utility;
using NicheImageRipper.SiteModules.Modules.DotParty.Models;
using NicheImageRipper.SiteModules.Modules.Google;
using Serilog;
using WebDriver = NicheImageRipper.Sdk.Driver.WebDriver;

namespace NicheImageRipper.SiteModules.Modules.DotParty;

public abstract class DotPartyParser : ParameterizedHtmlParser, IUpdatableHtmlParser, ICustomSettingsHtmlParser
{
    private const int PageSize = 50;

    private static readonly string[] AttachmentExtensions =
        [".zip", ".rar", ".mp4", ".webm", ".psd", ".clip", ".m4v", ".7z", ".jpg", ".png", ".webp"];

    private static readonly string[] ParsableSites = ["drive.google.com", "mega.nz", /*"sendvid.com",*/ "dropbox.com"];

    protected abstract string[] OwnHosts { get; }
    protected abstract string CachePath { get; }

    /// <summary>The parser name, whose site config holds the <see cref="DotPartySettings"/>.</summary>
    protected abstract string SettingsName { get; }

    public static Type CustomSettingsType => typeof(DotPartySettings);

    /// <summary><see cref="HtmlParser.FilenameScheme"/>, or the creator's own scheme from the site settings.</summary>
    private FilenameScheme _filenameScheme;

    // New posts are usually just appended, so only fetching posts newer than the last rip is the default. A full diff
    // refetches every post to also catch posts imported with an older publish date and posts that were removed.
    // Native files are content-addressed (see GetItemKey), so a changed file is a new item and needs no version.
    public static GalleryUpdateStrategy DefaultUpdateStrategy => GalleryUpdateStrategy.NewItemsOnly;

    public static GalleryUpdateStrategy[] SupportedUpdateStrategies =>
        [GalleryUpdateStrategy.NewItemsOnly, GalleryUpdateStrategy.FullDiff];

    public NewItemPlacement NewItemPlacement => NewItemPlacement.End;
    public GalleryUpdateContext? UpdateContext { get; set; }

    /// <summary>The newest post from the last rip, where fetching posts can stop; null when every post is needed.</summary>
    private string? StopAtPostId =>
        UpdateContext is { Strategy: GalleryUpdateStrategy.NewItemsOnly } context ? context.PreviousCursor : null;

    /// <summary>
    ///     Native files are keyed by path, as the same file can be served from a different <c>nX</c> server subdomain
    ///     between rips.
    /// </summary>
    public string GetItemKey(FileLink link) => IsNativeLink(link.Url) ? new Uri(link.Url).AbsolutePath : link.Url;

    protected DotPartyParser(WebDriver driver,
                             Dictionary<string, string> requestHeaders,
                             FilenameScheme filenameScheme = FilenameScheme.Original) : base(driver,
        requestHeaders, filenameScheme)
    {
        var handler = new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
        };
        HttpClient = RateLimitingHandler.CreateClient(handler);
        // Needed due to DDG issues according to kemono themselves
        HttpClient.DefaultRequestHeaders.Add("Accept", "text/css");
    }

    /// <summary>
    ///     Parses the HTML for kemono.cr and coomer.cr and extracts the relevant information necessary for downloading images from the site
    /// </summary>
    /// <param name = "cancellationToken">A token to monitor for cancellation requests</param>
    /// <returns></returns>
    protected async Task<RipInfo> DotPartyParse(CancellationToken cancellationToken = default)
    {
        var domainUrl =
            new Uri(CurrentUrl).GetLeftPart(UriPartial.Authority); // e.g. "https://kemono.cr", "https://coomer.st"
        _filenameScheme = ResolveFilenameScheme();

        var cached = TryLoadCachedPosts();
        var (dirName, posts) = cached ?? await GetAndCachePosts(domainUrl, cancellationToken);
        // The API returns posts newest first (the newest post's id is the update cursor)
        var newestPostId = posts.Count > 0 ? posts[0].Post.Id : UpdateContext?.PreviousCursor;
        var chronologicalPosts = posts.AsEnumerable().Reverse().ToList();

        var (files, externalLinks) = await ParseAllPosts(domainUrl, chronologicalPosts, cancellationToken);

        var dedupExternalLinks = DeduplicateExternalLinks(externalLinks);
        ExternalLinkExtractor.SaveExternalLinks(dedupExternalLinks);
        var resolvedLinks = await ResolveEmbeddedLinks(files, cancellationToken);
        var unique = DeduplicateFileLinks(resolvedLinks);

        File.Delete(CachePath);
        var ripInfo = await RipInfo.FromUrlListAsync(unique, dirName, _filenameScheme);
        ripInfo.UpdateCursor = newestPostId;
        return ripInfo;
    }

    /// <summary>The creator's scheme when the site settings have one for the <c>/{service}/user/{id}</c> URL.</summary>
    private FilenameScheme ResolveFilenameScheme()
    {
        var segments = new Uri(CurrentUrl).AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 3 || !segments[1].Equals("user", StringComparison.OrdinalIgnoreCase))
        {
            return FilenameScheme;
        }

        var (service, userId) = (segments[0], segments[2]);
        if (SiteSettings.Read<DotPartySettings>(SettingsName).GetFilenameScheme(service, userId) is not { } scheme)
        {
            return FilenameScheme;
        }

        Logger.Information("Using filename scheme {FilenameScheme} set for creator {Service}/{UserId}", scheme,
            service, userId);
        return scheme;
    }

    private bool IsNativeLink(string link)
    {
        try
        {
            var linkHost = new Uri(link).Host;
            return OwnHosts.Any(own =>
                linkHost.Equals(own, StringComparison.OrdinalIgnoreCase) ||
                linkHost.EndsWith("." + own, StringComparison.OrdinalIgnoreCase));
        }
        catch (UriFormatException)
        {
            return false;
        }
    }

    private async Task<List<StringFileLinkWrapper>> ResolveEmbeddedLinks(List<StringFileLinkWrapper> files,
                                                                         CancellationToken cancellationToken = default)
    {
        var stringLinks = new List<StringFileLinkWrapper>();
        // The same external link is often in several posts, or twice in one (as a link and as plain text), and each
        // resolve is a request (a Drive folder is one per subfolder), so only resolve each once
        var resolved = new HashSet<string>();
        foreach (var link in files)
        {
            if (IsNativeLink(link))
            {
                stringLinks.Add(link);
                continue;
            }

            if (!resolved.Add(GetResolveKey(link.ToString())))
            {
                continue;
            }

            try
            {
                var parser = CreateParser(link);
                var ripInfo = await parser.Parse(link, cancellationToken);
                stringLinks.AddRange(ripInfo);
            }
            catch (ParameterizedParserNotFound)
            {
                stringLinks.Add(link);
            }
        }

        return stringLinks;
    }

    /// <summary>
    ///     What makes an external link the same as another: Drive links to one file differ by their query
    ///     (<c>?usp=sharing</c>, <c>?usp=share_link</c>) and path form, so they're keyed by the Drive ID.
    /// </summary>
    private static string GetResolveKey(string link)
    {
        link = link.Trim();
        return link.Contains("drive.google.com", StringComparison.OrdinalIgnoreCase)
            ? "gdrive:" + GDriveHelper.ExtractId(link).Id
            : link;
    }

    private static Dictionary<string, List<string>> DeduplicateExternalLinks(
        Dictionary<string, List<string>> externalLinks)
    {
        foreach (var site in ExternalSites)
        {
            externalLinks[site] = externalLinks[site].RemoveDuplicates();
        }

        return externalLinks;
    }

    private List<StringFileLinkWrapper> DeduplicateFileLinks(List<StringFileLinkWrapper> stringLinks)
    {
        // This may be able to be removed as RipInfo.FromUrlList also removes duplicates
        var seen = new HashSet<string>();
        var unique = new List<StringFileLinkWrapper>();
        foreach (var link in stringLinks)
        {
            var linkStr = link.ToString();
            if (linkStr.Contains("puu.sh"))
            {
                // Site not responding correctly
                continue;
            }

            // Only native links get duplicated. External links (and resolved links carrying a non-URL identifier,
            // e.g. a GDrive file ID) can share a last path segment without being the same file
            if (!IsNativeLink(link))
            {
                unique.Add(link);
                continue;
            }

            var fileName = linkStr.Split("/")[^1];
            if (seen.Add(fileName))
            {
                unique.Add(link);
            }
        }

        return unique;
    }

    private async Task<(List<StringFileLinkWrapper> Files, Dictionary<string, List<string>> ExternalLinks)>
        ParseAllPosts(
            string domainUrl, List<DotPartyPostResponse> posts, CancellationToken cancellationToken = default)
    {
        var files = new List<StringFileLinkWrapper>();
        var externalLinks = ExternalLinkExtractor.CreateExternalLinkDict();
        var numPosts = posts.Count;

        foreach (var (i, postResponse) in posts.Enumerate())
        {
            Logger.Information("Parsing post {PostNum} of {TotalPosts}", i + 1, numPosts);
            await ParsePost(postResponse, domainUrl, files, externalLinks, cancellationToken);
        }

        return (files, externalLinks);
    }

    private async Task ParsePost(DotPartyPostResponse response, string domainUrl, List<StringFileLinkWrapper> files,
                                 Dictionary<string, List<string>> externalLinks,
                                 CancellationToken cancellationToken = default)
    {
        var post = response.Post;
        var serverMap = BuildServerMap(response);

        Logger.Debug("Post ID: {PostId}", post.Id);
        var soup = await Soupify(post.Content, urlString: false, cancellationToken: cancellationToken);
        DotPartyLinkFixer.FixLinks(soup);
        Logger.Debug("Fixed links in post content for post {PostId}", post.Id);

        var links = soup.SelectNodesSafe("//a").GetNullableHrefs().OfType<string>().ToList();
        var possibleLinks = ExtractPossibleLinkText(soup);

        var postExternalLinks = ExternalLinkExtractor.ExtractExternalUrls(links);
        MergeExternalLinks(postExternalLinks, DotPartyExternalLinkExtractor.ExtractPossibleExternalUrls(possibleLinks));
        MergeExternalLinks(externalLinks, postExternalLinks);

        AddMainFile(post, domainUrl, serverMap, files);
        await AddAttachments(response, domainUrl, serverMap, files, cancellationToken);

        var extractedAttachments = links.Where(l => AttachmentExtensions.Any(l.Contains))
                                        .Select(l => l.Contains(domainUrl) || l.Contains("http") ? l : domainUrl + l)
                                        .ToList();
        files.AddRange(extractedAttachments.ToStringFileLinks());

        // Only this post's links: externalLinks holds every post's so far, and re-adding those for each post queued
        // each external link once per later post
        foreach (var site in ParsableSites)
        {
            files.AddRange(postExternalLinks[site].ToStringFileLinkWrapperList());
        }
    }

    private static List<string> ExtractPossibleLinkText(HtmlAgilityPack.HtmlNode soup)
    {
        var possibleLinks = new List<string>();

        var possibleLinksP = soup.SelectNodes("//p");
        if (possibleLinksP is not null)
        {
            possibleLinks.AddRange(possibleLinksP.Select(p => p.InnerText));
        }

        var possibleLinksDiv = soup.SelectNodes("//div");
        if (possibleLinksDiv is not null)
        {
            possibleLinks.AddRange(possibleLinksDiv.Select(d => d.InnerText));
        }

        return possibleLinks;
    }

    private static void MergeExternalLinks(Dictionary<string, List<string>> into, Dictionary<string, List<string>> from)
    {
        foreach (var site in from.Keys)
        {
            into[site].AddRange(from[site]);
        }
    }

    private void AddMainFile(DotPartyPostFull post, string domainUrl,
                             IReadOnlyDictionary<string, string> serverMap, List<StringFileLinkWrapper> files)
    {
        var file = post.File;
        if (file.Path is null)
        {
            return;
        }

        var url = ResolveUrl(file.Path, domainUrl, serverMap, post);
        // if path is not null, name should also not be null
        files.Add(FileLink.WithFilename(url, file.Name!, _filenameScheme));
    }

    private async Task AddAttachments(DotPartyPostResponse response, string domainUrl,
                                      IReadOnlyDictionary<string, string> serverMap,
                                      List<StringFileLinkWrapper> files, CancellationToken cancellationToken = default)
    {
        var attachments = response.Attachments ?? (IReadOnlyList<DotPartyAttachmentShort>)response.Post.Attachments;

        foreach (var attachment in attachments)
        {
            if (attachment.Path is null)
            {
                Logger.Warning("Attachment {AttachmentName} has no path, skipping", attachment.Name);
                continue;
            }
            
            var attachmentUrl = ResolveUrl(attachment.Path, domainUrl, serverMap, response.Post);
            var specialCaseLinks = await CheckForSpecialCase(attachment.Name, attachmentUrl, cancellationToken);

            if (specialCaseLinks is null)
            {
                var filename = attachment.Name is not null
                    ? DotPartyExternalLinkExtractor.ReplacePlusWithSpaceInFilename(attachment.Name)
                    : "";
                files.Add(FileLink.WithFilename(attachmentUrl, filename, _filenameScheme));
            }
            else
            {
                files.AddRange(specialCaseLinks.ToStringFileLinks());
            }
        }
    }

    private async Task<List<string>?> CheckForSpecialCase(string? attachmentName, string attachmentUrl,
                                                          CancellationToken cancellationToken = default)
    {
        if (attachmentName is null ||
            !attachmentName.Contains("download", StringComparison.InvariantCultureIgnoreCase) ||
            !attachmentName.EndsWith(".txt")) // fanbox/user/4565149/
        {
            return null;
        }

        Logger.Debug("Fetching: {AttachmentUrl}", attachmentUrl);
        var response = await HttpClient.GetAsync(attachmentUrl, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            Logger.Warning("Failed to retrieve special case attachment at {AttachmentUrl}", attachmentUrl);
            return null;
        }

        var content = await response.Content.ReadAsStringAsync(cancellationToken);
        return content.Split('\n')
                      .Where(line => line.StartsWith("https://mega.nz/"))
                      .Select(line => line.Trim(' ', '\r', '\n', '\t'))
                      .ToList();
    }

    private static Dictionary<string, string> BuildServerMap(DotPartyPostResponse r) =>
        (r.Attachments ?? []).Select(a => (a.Path, Server: (string?)a.Server))
                             .Concat((r.Videos ?? []).Select(v => (v.Path, v.Server)))
                             .Concat((r.Previews ?? []).Select(p =>
                                  (Path: (string?)p.Path, Server: (string?)p.Server))) // last: previews may be thumbnail servers
                             .Where(t => t.Path is not null && t.Server is not null)
                             .GroupBy(t => t.Path!)
                             .ToDictionary(g => g.Key, g => g.First().Server!);

    private string ResolveUrl(string path, string domainUrl, IReadOnlyDictionary<string, string> serverMap,
                              DotPartyPostFull post)
    {
        Logger.Debug("Resolving URL for path {Path}", path);
        return path.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            ? path
            : BuildFileUrl(path, serverMap.GetValueOrDefault(path), domainUrl, post);
    }

    private (string DirName, List<DotPartyPostResponse> Posts)? TryLoadCachedPosts()
    {
        if (!File.Exists(CachePath))
        {
            return null;
        }

        var cache = JsonUtility.Deserialize<Dictionary<string, DotPartyCache>>(CachePath);
        if (cache is null || !cache.TryGetValue(CurrentUrl, out var siteCache))
        {
            return null;
        }

        // A cache from an update rip only holds the posts after its cursor, so it's only valid for the same update
        if (siteCache.UpdateCursor != StopAtPostId)
        {
            Logger.Debug("Ignoring cached data for {Url}: fetched for a different update", CurrentUrl);
            return null;
        }

        Logger.Information("Using cached data for {Url}", CurrentUrl);
        return (siteCache.DirName, siteCache.Posts);
    }

    private async Task<(string, List<DotPartyPostResponse>)> GetAndCachePosts(
        string domainUrl, CancellationToken cancellationToken = default)
    {
        var (dirName, posts) = await GetPosts(domainUrl, cancellationToken);
        var siteCache = new DotPartyCache
        {
            DirName = dirName,
            Posts = posts,
            UpdateCursor = StopAtPostId
        };
        var cache = new Dictionary<string, DotPartyCache>
        {
            [CurrentUrl] = siteCache
        };
        JsonUtility.Serialize(CachePath, cache);
        return (dirName, posts);
    }

    private async Task<(string, List<DotPartyPostResponse>)> GetPosts(string domainUrl,
                                                                      CancellationToken cancellationToken = default)
    {
        var baseUrl = CurrentUrl;
        var urlSplit = baseUrl.Split("/");
        var sourceSite = urlSplit[3];
        baseUrl = string.Join("/", urlSplit[3..6]).Split("?")[0];
        baseUrl = $"{domainUrl}/api/v1/{baseUrl}";
        Logger.Debug("Base URL: {BaseUrl}", baseUrl);
        var profileUrl = $"{baseUrl}/profile";
        Logger.Debug("Profile URL: {ProfileUrl}", profileUrl);
        var response = await RetryUntil(async () =>
            {
                var r = await HttpClient.GetAsync(profileUrl, cancellationToken);
                Logger.Debug("Profile page response: {StatusCode}", r.StatusCode);
                return r;
            }, (response) => response.IsSuccessStatusCode, "Failed to get profile page", delay: 5000,
            cancellationToken: cancellationToken);
        var profile = await response.Content.ReadFromJsonAsync<DotPartyProfile>(cancellationToken: cancellationToken);
        var dirName = profile!.Name;
        dirName = $"{dirName} - ({sourceSite})";
        Logger.Information("Parsed profile page: {DirName}", dirName);
        var posts = new List<DotPartyPostResponse>();
        var stopAtPostId = StopAtPostId;
        var reachedKnownPost = false;
        var page = 0;
        while (!reachedKnownPost)
        {
            response = await RetryUntil(async () =>
                {
                    var r = await HttpClient.GetAsync($"{baseUrl}/posts?o={page * PageSize}", cancellationToken);
                    Logger.Debug("Page response: {StatusCode}", r.StatusCode);
                    return r;
                }, (r) => r.IsSuccessStatusCode, $"Failed to get page {page + 1}", delay: 5000,
                cancellationToken: cancellationToken);
            page++;
            Logger.Debug("Retrieving page {PageNum} of size {PageSize}", page, PageSize);
            var jsonPosts =
                await response.Content.ReadFromJsonAsync<List<DotPartyPostShort>>(cancellationToken: cancellationToken);
            if (jsonPosts is null)
            {
                throw new RipperException($"Failed to get posts on page {page}");
            }

            var ids = jsonPosts.Select(post => post.Id);
            foreach (var (i, id)in ids.Enumerate())
            {
                if (id == stopAtPostId)
                {
                    Logger.Information("Reached post {PostId} from the last rip; {NewPosts} new posts", id,
                        posts.Count);
                    reachedKnownPost = true;
                    break;
                }

                Logger.Debug("Retrieving post {PostId}", id);
                response = await RetryUntil(async () =>
                    {
                        var r = await HttpClient.GetAsync($"{baseUrl}/post/{id}", cancellationToken);
                        Logger.Debug("Post response: {StatusCode}", r.StatusCode);
                        return r;
                    }, (r) => r.IsSuccessStatusCode, $"Failed to get post {id}", delay: 15000,
                    cancellationToken: cancellationToken);

                var rawJson = await response.Content.ReadAsStringAsync(cancellationToken);
                var postJson = DeserializePost(rawJson);
                posts.Add(postJson);

                if ((i + 1) % 50 == 0)
                {
                    await Sleep(1000, cancellationToken);
                }
            }

            if (reachedKnownPost)
            {
                break;
            }

            if (jsonPosts.Count < PageSize)
            {
                Logger.Debug("Reached end of posts");
                break;
            }

            await Sleep(UiSettleDelay, cancellationToken);
        }

        return (dirName, posts);
    }

    protected abstract DotPartyPostResponse DeserializePost(string rawJson);
    protected abstract string BuildFileUrl(string path, string? server, string domainUrl, DotPartyPostFull post);

    private async Task<List<string>?> CheckForSpecialCase(string domainUrl, string? attachmentName,
                                                          string attachmentPath,
                                                          CancellationToken cancellationToken = default)
    {
        List<string>? links = null;
        // ReSharper disable once InvertIf
        if (attachmentName is not null &&
            attachmentName.Contains("download", StringComparison.InvariantCultureIgnoreCase) &&
            attachmentName.EndsWith(".txt")) // fanbox/user/4565149/
        {
            links ??= [];
            var attachmentUrl = attachmentPath.StartsWith("https://") ? attachmentPath : domainUrl + attachmentPath;
            Logger.Debug("Fetching: {AttachmentUrl}", attachmentUrl);
            var response = await HttpClient.GetAsync(attachmentUrl, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                Logger.Warning("Failed to retrieve special case attachment at {AttachmentUrl}", attachmentUrl);
                return null;
            }

            var content = await response.Content.ReadAsStringAsync(cancellationToken);
            var lines = content.Split('\n');
            links.AddRange(lines.Where(line => line.StartsWith("https://mega.nz/"))
                                .Select(line => line.Trim(' ', '\r', '\n', '\t')));
        }

        return links;
    }
}