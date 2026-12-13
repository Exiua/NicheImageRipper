using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Acornima;
using HtmlAgilityPack;
using NicheImageRipper.Sdk.Configuration;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.Exceptions;
using NicheImageRipper.Sdk.Features;
using NicheImageRipper.Sdk.SiteParsing;
using NicheImageRipper.Sdk.Utility;
using NicheImageRipper.SiteModules.Modules.Comix.Models;
using WebDriver = NicheImageRipper.Sdk.Driver.WebDriver;

namespace NicheImageRipper.SiteModules.Modules.Comix;

/// <summary>
///     Rips a whole title or a single chapter from comix.to. The API needs every URL signed and encrypts some response
///     bodies, with a key that lives in the site's <c>apicore</c> script. The parser runs that script in Jint to read
///     the key (see <see cref="ComixKeyReader"/>) and talks to the site over HTTP. The browser is only used when the
///     site asks for its Turnstile check, which needs a visible one (see <see cref="PassSiteCheckAsync"/>).
/// </summary>
public partial class ComixParser : HtmlParser, IHtmlParser, ICustomSettingsHtmlParser, IUpdatableHtmlParser, INoDownloadRefererHtmlParser
{
    public static string ParserName => "comix";
    public static string[] SupportedUrls { get; } = ["https://comix.to/", "https://comix.ws/"];
    public static Type CustomSettingsType => typeof(ComixSettings);

    // Chapters are only added, so an update only fetches the pages of chapters not ripped yet. A full diff fetches
    // every chapter's pages again, to put chapters uploaded out of order (e.g. a missing chapter 5) in their place.
    public static GalleryUpdateStrategy DefaultUpdateStrategy => GalleryUpdateStrategy.NewItemsOnly;

    public static GalleryUpdateStrategy[] SupportedUpdateStrategies =>
        [GalleryUpdateStrategy.NewItemsOnly, GalleryUpdateStrategy.FullDiff];

    public GalleryUpdateContext? UpdateContext { get; set; }

    private const string ApiPrefix = "/api/v1";
    private const string EncryptedBodyVersion = "3";
    private const string CaptchaRequired = "captcha_required";
    private static readonly HashSet<string> KeyRefusals = ["key_retired", "invalid_token"];
    private const string WafChallengePath = "/@waf/challenge";
    private const string WafVerifyPath = "/@waf/verify";
    private const string WafPassCookie = "waf_pass";
    private const int ChapterPageLimit = 100;
    private static readonly TimeSpan SiteCheckTimeout = TimeSpan.FromMinutes(3);
    private const string SitePassFile = "comix_site_pass.json";
    private static int FlareSolverrAttempts => Config.GetMaxAttempts();
    private static readonly TimeSpan FlareSolverrRetryDelay = TimeSpan.FromSeconds(5);
    private static readonly SemaphoreSlim SitePassFileLock = new(1, 1);
    private static readonly TimeSpan BadGatewayRetryDelay = TimeSpan.FromSeconds(5);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private string _origin = "";
    private ComixSiteKey? _key;
    private string? _keyBuild;
    private string? _rereadForBuild;
    private DateTime _nextApiCall = DateTime.MinValue;
    private readonly CookieContainer _cookies = new();
    private string _userAgent = Config.UserAgent;

    /// <summary>Item keys of the links the last <see cref="Parse"/> returned, by URL.</summary>
    private readonly Dictionary<string, string> _itemKeys = [];

    public ComixParser(WebDriver driver, Dictionary<string, string> requestHeaders,
                       FilenameScheme filenameScheme = FilenameScheme.Original) : base(driver, requestHeaders,
        IHtmlParser.GetFilenameScheme<ComixParser>(filenameScheme))
    {
        HttpClient = RateLimitingHandler.CreateClient(new HttpClientHandler
        {
            CookieContainer = _cookies,
            AutomaticDecompression = DecompressionMethods.All
        });
    }

    // Everything goes over HTTP; the browser is only opened for the site check
    protected override bool RequiresNavigation => false;

    /// <summary>
    ///     Gets the page images of every chapter of a title (one upload per chapter, see
    ///     <see cref="ComixChapterSelector"/>), or of the single chapter a chapter URL points at. On an update rip,
    ///     chapters already ripped keep the upload they were ripped from, and with
    ///     <see cref="GalleryUpdateStrategy.NewItemsOnly"/> only the other chapters' pages are fetched.
    /// </summary>
    /// <returns>A RipInfo object containing the image links and the directory name</returns>
    public override async Task<RipInfo> Parse(CancellationToken cancellationToken = default)
    {
        var target = ComixUrl.Parse(GivenUrl) ??
                     throw new RipperException($"Not a Comix title or chapter URL: {GivenUrl}");
        _origin = target.Origin;
        _itemKeys.Clear();
        await LoadSitePassAsync(cancellationToken);

        var manga = (await GetAsync<ComixResponse<ComixManga>>($"manga/{target.MangaId}", [], cancellationToken))
            .Result;
        var knownChapterIds = GetKnownChapterIds(UpdateContext);
        List<ComixChapterPick> picks;
        if (target.ChapterId is { } chapterId)
        {
            picks = [new ComixChapterPick(new ComixChapter { Id = chapterId }, target.ChapterLabel!)];
        }
        else
        {
            var groups = SiteSettings.Read<ComixSettings>(ParserName).For(target.MangaId);
            if (groups is not null)
            {
                Logger.Debug("Allowed groups for {MangaId}: {Groups} (fallback: {Fallback})", target.MangaId,
                    groups.Groups, groups.Fallback);
            }

            var selection = ComixChapterSelector.Select(await GetChaptersAsync(target.MangaId, cancellationToken),
                groups, knownChapterIds);
            if (selection.Skipped.Count > 0)
            {
                Logger.Information("Skipping {Count} chapters of {Title} that no allowed group uploaded: {Chapters}",
                    selection.Skipped.Count, manga.Title, selection.Skipped);
            }

            picks = selection.Picks;
        }

        var newOnly = UpdateContext?.Strategy == GalleryUpdateStrategy.NewItemsOnly;
        var toFetch = newOnly ? picks.Where(p => !knownChapterIds.Contains(p.Chapter.Id)).ToList() : picks;
        Logger.Debug("Ripping {Count} of {Total} chapters of {Title}", toFetch.Count, picks.Count, manga.Title);

        var images = new List<StringFileLinkWrapper>();
        foreach (var (chapter, label) in toFetch)
        {
            var pages = (await GetAsync<ComixResponse<ComixChapterPagesResult>>($"chapters/{chapter.Id}",
                [new("v", "0"), new("w", "0")], cancellationToken)).Result.Pages;
            Logger.Debug("Chapter {Label} ({Id}) has {Count} pages", label, chapter.Id, pages.Items.Count);
            var links = GetPageLinks(label, pages.Items.Select(p => p.Url), FilenameScheme);
            for (var i = 0; i < links.Count; i++)
            {
                _itemKeys[links[i].Url] = GetItemKey(chapter.Id, i);
                images.Add(links[i]);
            }
        }

        var dirName = string.IsNullOrWhiteSpace(manga.Title) ? target.MangaId : manga.Title;
        return await RipInfo.FromUrlListAsync(images, dirName, FilenameScheme);
    }

    /// <summary>Pages are keyed by chapter id and page index, as image URLs can move between CDN hosts.</summary>
    public string GetItemKey(FileLink link) => _itemKeys.GetValueOrDefault(link.Url, link.Url);

    public static string GetItemKey(int chapterId, int pageIndex) => $"chapter:{chapterId}/{pageIndex}";

    /// <summary>Ids of the chapters with pages among the items already ripped.</summary>
    public static HashSet<int> GetKnownChapterIds(GalleryUpdateContext? context) =>
        context?.KnownItemKeys
               .Select(key => ItemKeyRegex().Match(key))
               .Where(match => match.Success)
               .Select(match => int.Parse(match.Groups[1].Value))
               .ToHashSet() ?? [];

    private async Task<List<ComixChapter>> GetChaptersAsync(string mangaId, CancellationToken cancellationToken)
    {
        var chapters = new List<ComixChapter>();
        for (var page = 1;; page++)
        {
            var result = (await GetAsync<ComixResponse<ComixChapterPage>>($"manga/{mangaId}/chapters",
            [
                new("page", page.ToString()),
                new("limit", ChapterPageLimit.ToString()),
                new("order[number]", "desc"),
                new("v", "0"),
                new("w", "0")
            ], cancellationToken)).Result;
            chapters.AddRange(result.Items);
            if (result.Meta.Page >= result.Meta.LastPage || result.Items.Count == 0)
            {
                return chapters;
            }
        }
    }

    /// <summary>Page links named <c>{chapter}-{page}{ext}</c>, so chapters sort together in one folder.</summary>
    public static List<FileLink> GetPageLinks(string chapterLabel, IEnumerable<string> urls,
                                              FilenameScheme filenameScheme)
    {
        return urls.Select((url, i) =>
                   {
                       var ext = Path.GetExtension(new Uri(url).AbsolutePath);
                       return FileLink.WithFilename(url, $"{chapterLabel}-{i + 1}{ext}", filenameScheme);
                   })
                   .ToList();
    }

    #region API

    private const string HtmlAccept = "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8";
    private const string ScriptAccept = "*/*";
    private const string ApiAccept = "application/json";

    /// <summary>
    ///     Signs and sends an API GET, decrypting the body when the response says it's encrypted. Retries once after
    ///     a site check, a retired key or a 502, like the site's own client.
    /// </summary>
    private async Task<T> GetAsync<T>(string relativePath, KeyValuePair<string, string>[] query,
                                      CancellationToken cancellationToken, bool retried = false)
    {
        var key = await GetKeyAsync(cancellationToken);
        var path = $"{ApiPrefix}/{relativePath}";
        var url = BuildUrl(path, query, key.Sign(path, query));
        await PaceAsync(cancellationToken);
        using var response = await SendAsync(url, ApiAccept, xhr: true, cancellationToken);
        var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        var encrypted = GetHeader(response, "x-enc") == EncryptedBodyVersion;
        var body = encrypted ? "" : Encoding.UTF8.GetString(bytes);
        var onSiteCheck = IsSiteCheck(response);
        if (response.IsSuccessStatusCode && !onSiteCheck)
        {
            NoteBuild(GetHeader(response, "x-build-id"));
            return Deserialize<T>(encrypted ? key.Decrypt(bytes) : body, relativePath);
        }

        var refusal = onSiteCheck ? null : TryReadRefusal(response, body);
        var reason = refusal?.Error ?? refusal?.CodeText;
        if (!retried)
        {
            if (onSiteCheck || refusal?.Error == CaptchaRequired)
            {
                Logger.Debug("Comix asked for its site check on {Path}", relativePath);
                await PassSiteCheckAsync(cancellationToken);
                return await GetAsync<T>(relativePath, query, cancellationToken, retried: true);
            }

            if (refusal?.CodeText is { } code && KeyRefusals.Contains(code))
            {
                Logger.Debug("Comix refused the key ({Code}); reading it again", code);
                _key = null;
                return await GetAsync<T>(relativePath, query, cancellationToken, retried: true);
            }

            if (response.StatusCode == HttpStatusCode.BadGateway)
            {
                await Task.Delay(BadGatewayRetryDelay, cancellationToken);
                return await GetAsync<T>(relativePath, query, cancellationToken, retried: true);
            }
        }

        throw new RipperException($"Comix API returned {(int)response.StatusCode} for {relativePath}" +
                                  (onSiteCheck ? " (site check)" : reason is null ? "" : $" ({reason})"));
    }

    /// <summary>A page or script from the site, passing the site check first if the request is sent to it.</summary>
    private async Task<string> FetchSiteTextAsync(string url, string accept, CancellationToken cancellationToken,
                                                  bool retried = false)
    {
        using var response = await SendAsync(url, accept, xhr: false, cancellationToken);
        if (IsSiteCheck(response))
        {
            if (retried)
            {
                throw new RipperException("Comix still asked for its site check after it was passed");
            }

            await PassSiteCheckAsync(cancellationToken);
            return await FetchSiteTextAsync(url, accept, cancellationToken, retried: true);
        }

        if (!response.IsSuccessStatusCode)
        {
            throw new RipperException($"Comix returned {(int)response.StatusCode} for {url}");
        }

        return await response.Content.ReadAsStringAsync(cancellationToken);
    }

    private Task<HttpResponseMessage> SendAsync(string url, string accept, bool xhr,
                                                CancellationToken cancellationToken)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, new Uri(new Uri(_origin), url));
        // The User-Agent of whatever passed the site check, in case the pass is tied to it
        request.Headers.TryAddWithoutValidation("User-Agent", _userAgent);
        request.Headers.TryAddWithoutValidation("Accept", accept);
        request.Headers.Referrer = new Uri(_origin + "/");
        if (xhr)
        {
            request.Headers.TryAddWithoutValidation("X-Requested-With", "XMLHttpRequest");
            request.Headers.TryAddWithoutValidation("X-Rt", "0");
        }

        return HttpClient.SendAsync(request, cancellationToken);
    }

    /// <summary>Whether the request was redirected to the site check.</summary>
    private static bool IsSiteCheck(HttpResponseMessage response) =>
        response.RequestMessage?.RequestUri?.AbsolutePath == WafChallengePath;

    private static string? GetHeader(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out var values) ? values.FirstOrDefault() : null;

    private static string BuildUrl(string path, IEnumerable<KeyValuePair<string, string>> query, string signature)
    {
        var parameters = query.Append(new KeyValuePair<string, string>("_", signature))
                              .Select(p => $"{Uri.EscapeDataString(p.Key)}={Uri.EscapeDataString(p.Value)}");
        return $"{path}?{string.Join('&', parameters)}";
    }

    /// <summary>About two API calls a second, with jitter; the Mihon extension limits itself to 2/s.</summary>
    private async Task PaceAsync(CancellationToken cancellationToken)
    {
        var wait = _nextApiCall - DateTime.UtcNow;
        if (wait > TimeSpan.Zero)
        {
            await Task.Delay(wait, cancellationToken);
        }

        _nextApiCall = DateTime.UtcNow + TimeSpan.FromMilliseconds(Random.Shared.Next(500, 1000));
    }

    private T Deserialize<T>(string json, string relativePath)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, JsonOptions) ??
                   throw new RipperException($"Comix API returned null for {relativePath}");
        }
        catch (JsonException e)
        {
            Logger.Error(e, "Unexpected Comix API response for {Path}: {Body}", relativePath,
                json.Length > 500 ? json[..500] : json);
            throw new RipperException($"Unexpected Comix API response for {relativePath}");
        }
    }

    private static ComixApiRefusal? TryReadRefusal(HttpResponseMessage response, string body)
    {
        if (response.Content.Headers.ContentType?.MediaType?.Contains("json", StringComparison.OrdinalIgnoreCase) !=
            true)
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<ComixApiRefusal>(body, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    #endregion

    #region Site check

    /// <summary>
    ///     Gets a <c>waf_pass</c> for the HTTP client: from FlareSolverr when it's configured, otherwise (or when its
    ///     pass doesn't work here) from a Turnstile token got in a visible browser. The pass is saved so later runs
    ///     can skip the check while it lasts.
    /// </summary>
    private async Task PassSiteCheckAsync(CancellationToken cancellationToken)
    {
        if (await TryPassSiteCheckWithFlareSolverrAsync(cancellationToken))
        {
            return;
        }

        await PassSiteCheckWithBrowserAsync(cancellationToken);
    }

    /// <summary>
    ///     Loads the site in FlareSolverr until its browser has passed the check and holds a new <c>waf_pass</c>,
    ///     then uses that pass (and FlareSolverr's User-Agent, which it may be tied to) here. The check is Comix's own
    ///     page rather than Cloudflare's, so FlareSolverr may return before the page has verified; asking again in
    ///     the same session picks up a pass set since.
    /// </summary>
    /// <returns>False when FlareSolverr isn't configured or didn't get a pass that works from the HTTP client.</returns>
    private async Task<bool> TryPassSiteCheckWithFlareSolverrAsync(CancellationToken cancellationToken)
    {
        if (!AvailableFeatureManager.AvailableFeatures.HasFeature(FeatureKeys.FlareSolverr,
                () => Config.FlareSolverrUri != ""))
        {
            return false;
        }

        var stale = GetSitePass()?.Value;
        Logger.Information("Comix wants its site check passed; trying FlareSolverr");
        try
        {
            if (stale is not null)
            {
                // A fresh session, so the browser doesn't hand back the pass that just stopped working
                await FlareSolverrManager.DeleteSession(suppressException: true, cancellationToken);
            }

            for (var attempt = 1; attempt <= FlareSolverrAttempts; attempt++)
            {
                var solution = await FlareSolverrManager.GetSiteSolution(_origin + "/",
                    cancellationToken: cancellationToken);
                var pass = solution.Cookies.FirstOrDefault(c => c.Name == WafPassCookie && c.Value != stale);
                if (pass is null)
                {
                    Logger.Debug("No new Comix pass from FlareSolverr yet (attempt {Attempt}, at {Url})", attempt,
                        solution.Url);
                    await Task.Delay(FlareSolverrRetryDelay, cancellationToken);
                    continue;
                }

                DateTimeOffset? expires = pass.Expiry > 0 ? DateTimeOffset.FromUnixTimeSeconds(pass.Expiry) : null;
                _userAgent = solution.UserAgent;
                SetSitePass(pass.Value, expires);
                if (!await SitePassWorksAsync(cancellationToken))
                {
                    Logger.Warning("Comix doesn't accept FlareSolverr's pass from the HTTP client; using a browser");
                    _userAgent = Config.UserAgent;
                    return false;
                }

                await SaveSitePassAsync(pass.Value, expires, cancellationToken);
                Logger.Information("Passed Comix's site check with FlareSolverr");
                return true;
            }

            Logger.Warning("FlareSolverr didn't pass Comix's site check; using a browser");
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            Logger.Warning(e, "FlareSolverr failed on Comix's site check; using a browser");
        }

        return false;
    }

    /// <summary>Whether the homepage loads without being sent to the site check.</summary>
    private async Task<bool> SitePassWorksAsync(CancellationToken cancellationToken)
    {
        using var response = await SendAsync(_origin + "/", HtmlAccept, xhr: false, cancellationToken);
        return response.IsSuccessStatusCode && !IsSiteCheck(response);
    }

    /// <summary>
    ///     Passes the site's Turnstile check the way keiyoushi's Comix extension does: gets a Turnstile token for the
    ///     site's key in a browser, then posts it to <c>/@waf/verify</c> from this parser's HTTP client, so the
    ///     <c>waf_pass</c> cookie is issued to the client that uses it.
    /// </summary>
    private async Task PassSiteCheckWithBrowserAsync(CancellationToken cancellationToken)
    {
        // Turnstile tokens aren't tied to a User-Agent, so the pass goes with the usual one
        _userAgent = Config.UserAgent;
        var challengeUrl = _origin + WafChallengePath;
        string challenge;
        using (var challengeResponse = await SendAsync(challengeUrl, HtmlAccept, xhr: false, cancellationToken))
        {
            challenge = await challengeResponse.Content.ReadAsStringAsync(cancellationToken);
        }

        var siteKey = TurnstileSiteKeyRegex().Match(challenge);
        if (!siteKey.Success)
        {
            throw new RipperException("Couldn't find the Turnstile site key on Comix's site check page");
        }

        var token = await GetTurnstileTokenAsync(siteKey.Groups[1].Value, cancellationToken);
        var request = new HttpRequestMessage(HttpMethod.Post, _origin + WafVerifyPath)
        {
            Content = JsonContent.Create(new Dictionary<string, string> { ["cf_turnstile_token"] = token })
        };
        request.Headers.TryAddWithoutValidation("User-Agent", _userAgent);
        request.Headers.TryAddWithoutValidation("Accept", ApiAccept);
        request.Headers.TryAddWithoutValidation("X-Requested-With", "XMLHttpRequest");
        request.Headers.Referrer = new Uri(challengeUrl);
        using var response = await HttpClient.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode || !IsVerified(body) || GetSitePass() is not { } pass)
        {
            Logger.Error("Comix didn't accept the Turnstile token: {Status} {Body}", (int)response.StatusCode,
                body.Length > 300 ? body[..300] : body);
            throw new RipperException("Comix didn't accept the Turnstile token");
        }

        DateTimeOffset? expires = pass.Expires == DateTime.MinValue ? null : new DateTimeOffset(pass.Expires);
        await SaveSitePassAsync(pass.Value, expires, cancellationToken);
        Logger.Information("Passed Comix's site check in the browser");
    }

    private static bool IsVerified(string body)
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            return json.RootElement.TryGetProperty("success", out var success) &&
                   success.ValueKind == JsonValueKind.True;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>
    ///     Gets a Turnstile token in a visible browser. Like keiyoushi's <c>getTurnstileToken</c>, it renders just the
    ///     widget, on a page of the site's own origin (Turnstile only works for the site its key belongs to), with
    ///     <c>interaction-only</c> appearance: it usually passes without showing anything, and only asks for a tick
    ///     when Turnstile wants one. Headless browsers usually fail Turnstile, so a headless driver is never used.
    /// </summary>
    private async Task<string> GetTurnstileTokenAsync(string siteKey, CancellationToken cancellationToken)
    {
        Logger.Information("Comix wants its site check passed; opening a browser for it (tick the checkbox if one " +
                           "appears)");
        var ownsBrowser = WebDriver.IsHeadless;
        WebDriver browser;
        try
        {
            browser = ownsBrowser ? new WebDriver(headless: false) : WebDriver;
        }
        catch (Exception e)
        {
            throw new RipperException("Comix's site check needs a visible browser, and one couldn't be opened", e);
        }

        try
        {
            var driver = browser.Driver;
            // A page of the site's origin for the widget. Most paths redirect to the site check, whose own scripts
            // could navigate away mid-check; the favicon is a plain 404 page outside the check.
            driver.Url = _origin + "/favicon.ico";
            driver.ExecuteScript(TurnstilePageScript, string.Format(TurnstilePage, JsonSerializer.Serialize(siteKey)));
            var deadline = DateTime.UtcNow + SiteCheckTimeout;
            while (DateTime.UtcNow < deadline)
            {
                await Task.Delay(500, cancellationToken);
                if (driver.ExecuteScript("return window.__nirTurnstile || null;") is not IDictionary<string, object?>
                    result)
                {
                    continue;
                }

                if (result.TryGetValue("token", out var token) && token is string { Length: > 0 } value)
                {
                    return value;
                }

                throw new RipperException(
                    $"Comix's site check failed in the browser (Turnstile error {(result.TryGetValue("error", out var error) ? error : "unknown")})");
            }

            throw new RipperException("Comix's site check wasn't passed in time");
        }
        finally
        {
            if (ownsBrowser)
            {
                browser.Dispose();
            }
        }
    }

    private const string TurnstilePageScript = "document.open(); document.write(arguments[0]); document.close();";

    /// <summary>The widget page; <c>{0}</c> is the JSON site key.</summary>
    private const string TurnstilePage = """
        <!DOCTYPE html>
        <html>
        <head>
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <style>html, body {{ margin: 0; height: 100%; display: flex; justify-content: center; align-items: center; }}</style>
        </head>
        <body>
            <div id="challenge"></div>
            <script>
                function onTurnstileLoad() {{
                    const done = result => {{ window.__nirTurnstile = result; }};
                    turnstile.render('#challenge', {{
                        sitekey: {0},
                        appearance: 'interaction-only',
                        callback: token => done({{ token }}),
                        'error-callback': e => done({{ error: String(e || 'unknown') }}),
                        'expired-callback': () => done({{ error: 'expired' }}),
                        'timeout-callback': () => done({{ error: 'timeout' }}),
                    }});
                }}
            </script>
            <script src="https://challenges.cloudflare.com/turnstile/v0/api.js?render=explicit&amp;onload=onTurnstileLoad"
                    onerror="window.__nirTurnstile = {{ error: 'script_load_failed' }}"></script>
        </body>
        </html>
        """;

    private Cookie? GetSitePass() => _cookies.GetCookies(new Uri(_origin))[WafPassCookie];

    private void SetSitePass(string value, DateTimeOffset? expires) =>
        _cookies.Add(new Uri(_origin), new Cookie(WafPassCookie, value, "/")
        {
            Expires = expires?.LocalDateTime ?? DateTime.MinValue
        });

    /// <summary>
    ///     A <c>waf_pass</c> cookie kept between runs, by site origin, with the User-Agent it was earned with (null
    ///     for the usual one).
    /// </summary>
    private sealed record SavedSitePass(string Value, DateTimeOffset? Expires, string? UserAgent = null);

    private async Task LoadSitePassAsync(CancellationToken cancellationToken)
    {
        var saved = await ReadSavedSitePassesAsync(cancellationToken);
        if (saved.TryGetValue(_origin, out var pass) && (pass.Expires is null || pass.Expires > DateTimeOffset.UtcNow))
        {
            SetSitePass(pass.Value, pass.Expires);
            _userAgent = pass.UserAgent ?? Config.UserAgent;
        }
    }

    private async Task SaveSitePassAsync(string value, DateTimeOffset? expires, CancellationToken cancellationToken)
    {
        await SitePassFileLock.WaitAsync(cancellationToken);
        try
        {
            var saved = await ReadSavedSitePassesAsync(cancellationToken);
            saved[_origin] = new SavedSitePass(value, expires,
                _userAgent == Config.UserAgent ? null : _userAgent);
            await AppData.WriteAllTextAsync(SitePassFile, JsonSerializer.Serialize(saved, JsonOptions),
                cancellationToken);
        }
        finally
        {
            SitePassFileLock.Release();
        }
    }

    private async Task<Dictionary<string, SavedSitePass>> ReadSavedSitePassesAsync(CancellationToken cancellationToken)
    {
        if (!AppData.Exists(SitePassFile))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, SavedSitePass>>(
                await AppData.ReadAllTextAsync(SitePassFile, cancellationToken), JsonOptions) ?? [];
        }
        catch (JsonException e)
        {
            Logger.Warning(e, "Ignoring unreadable {File}", SitePassFile);
            return [];
        }
    }

    #endregion

    #region Key

    /// <summary>
    ///     Reads the key the way the site's own pages load it: the homepage's <c>main</c> bundle imports a
    ///     <c>secure</c> module, which <see cref="ComixKeyReader"/> runs in Jint.
    /// </summary>
    private async Task<ComixSiteKey> GetKeyAsync(CancellationToken cancellationToken)
    {
        if (_key is not null)
        {
            return _key;
        }

        var home = new HtmlDocument();
        home.LoadHtml(await FetchSiteTextAsync(_origin + "/", HtmlAccept, cancellationToken));
        var mainSrc = home.DocumentNode.SelectSingleNode("//script[contains(@src, '/dist/main-')]")
                          ?.GetAttributeValue("src", "") ??
                      throw new RipperException("Couldn't find Comix's main script on its homepage");
        var mainUrl = new Uri(new Uri(_origin + "/"), WebUtility.HtmlDecode(mainSrc));
        var secure = SecureImportRegex().Match(
            await FetchSiteTextAsync(mainUrl.AbsoluteUri, ScriptAccept, cancellationToken));
        if (!secure.Success)
        {
            throw new RipperException($"Couldn't find the secure module import in {mainUrl}");
        }

        var secureUrl = new Uri(mainUrl, secure.Groups[1].Value);
        var source = await FetchSiteTextAsync(secureUrl.AbsoluteUri, ScriptAccept, cancellationToken);
        try
        {
            _key = ComixKeyReader.Read(source, _origin, _userAgent) ??
                   throw new RipperException($"Couldn't find Comix's API key in {secureUrl}");
        }
        catch (ParseErrorException e)
        {
            throw new RipperException($"Couldn't parse {secureUrl} to read Comix's API key", e);
        }

        var build = BuildIdRegex().Match(mainUrl.Segments[^1]);
        _keyBuild = build.Success ? build.Groups[1].Value : null;
        Logger.Debug("Read Comix key {Kid} from build {Build}", _key.Id, _keyBuild);
        return _key;
    }

    /// <summary>
    ///     Drops the key when the API reports a newer site build than the one it came from, since a new build may
    ///     ship a new key. Only once per build, in case the page keeps serving the old bundle.
    /// </summary>
    private void NoteBuild(string? buildId)
    {
        if (buildId is null || _keyBuild is null || buildId == _rereadForBuild || !IsNewerBuild(buildId, _keyBuild))
        {
            return;
        }

        Logger.Debug("Comix build changed from {Old} to {New}; reading the key again", _keyBuild, buildId);
        _rereadForBuild = buildId;
        _key = null;
    }

    /// <summary>Build ids are base-36 numbers that grow with each build.</summary>
    public static bool IsNewerBuild(string theirs, string ours) =>
        ParseBase36(theirs) is { } theirNumber && ParseBase36(ours) is { } ourNumber && theirNumber > ourNumber;

    private static long? ParseBase36(string value)
    {
        if (value.Length is 0 or > 12)
        {
            return null;
        }

        long number = 0;
        foreach (var c in value.ToLowerInvariant())
        {
            int digit;
            if (char.IsAsciiDigit(c))
            {
                digit = c - '0';
            }
            else if (char.IsAsciiLetterLower(c))
            {
                digit = c - 'a' + 10;
            }
            else
            {
                return null;
            }

            number = number * 36 + digit;
        }

        return number;
    }

    #endregion

    /// <summary>
    ///     A title URL (<c>https://comix.to/title/abc12-some-name</c>) or a chapter URL
    ///     (<c>https://comix.to/title/abc12-some-name/1234567-chapter-5</c>).
    /// </summary>
    public sealed record ComixUrl(string Origin, string MangaId, int? ChapterId, string? ChapterLabel)
    {
        public static ComixUrl? Parse(string url)
        {
            var match = ComixUrlRegex().Match(url);
            if (!match.Success)
            {
                return null;
            }

            var mangaId = match.Groups["slug"].Value.Split('-')[0];
            if (mangaId == "")
            {
                return null;
            }

            int? chapterId = match.Groups["chapter"].Success ? int.Parse(match.Groups["chapter"].Value) : null;
            var label = match.Groups["label"].Success ? match.Groups["label"].Value : null;
            return new ComixUrl($"https://{match.Groups["host"].Value.ToLowerInvariant()}", mangaId, chapterId, label);
        }
    }

    [GeneratedRegex(@"\./(secure-[\w-]+\.js)")]
    private static partial Regex SecureImportRegex();

    [GeneratedRegex("""sitekey:\s*["']([^"']+)["']""")]
    private static partial Regex TurnstileSiteKeyRegex();

    [GeneratedRegex("^main-([a-z0-9]+)-")]
    private static partial Regex BuildIdRegex();

    [GeneratedRegex(@"^chapter:(\d+)/\d+$")]
    private static partial Regex ItemKeyRegex();

    [GeneratedRegex(@"^(?:https?://)?(?:www\.)?(?<host>comix\.(?:to|ws))/title/(?<slug>[^/?#]+)(?:/(?<chapter>\d+)-chapter-(?<label>[^/?#]+))?",
        RegexOptions.IgnoreCase)]
    private static partial Regex ComixUrlRegex();
}
