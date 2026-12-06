using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.Exceptions;
using NicheImageRipper.Sdk.SiteParsing;
using NicheImageRipper.SiteModules.Modules.Comix.Models;
using WebDriver = NicheImageRipper.Sdk.Driver.WebDriver;

namespace NicheImageRipper.SiteModules.Modules.Comix;

/// <summary>
///     Rips a whole title or a single chapter from comix.to. The API needs every URL signed and encrypts some response
///     bodies, with a key that lives in the site's <c>apicore</c> script. The parser imports that script in the browser
///     to read the key, then signs and decrypts in C#. API calls go through the browser's <c>fetch</c>, so they carry
///     the <c>waf_pass</c> cookie, User-Agent and TLS fingerprint that passed the site's Turnstile check.
/// </summary>
public partial class ComixParser : HtmlParser, IHtmlParser
{
    public static string ParserName => "comix";
    public static string[] SupportedUrls { get; } = ["https://comix.to/", "https://comix.ws/"];

    private const string ApiPrefix = "/api/v1";
    private const string EncryptedBodyVersion = "2";
    private const string CaptchaRequired = "captcha_required";
    private static readonly HashSet<string> KeyRefusals = ["key_retired", "invalid_token"];
    private const string WafChallengePath = "/@waf/challenge";
    private const string WafPassCookie = "waf_pass";
    private const int ChapterPageLimit = 100;
    private const int OfficialGroupId = 10702;
    private static readonly TimeSpan SiteCheckTimeout = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan BadGatewayRetryDelay = TimeSpan.FromSeconds(5);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private string _origin = "";
    private ComixSiteKey? _key;
    private string? _keyBuild;
    private string? _rereadForBuild;
    private DateTime _nextApiCall = DateTime.MinValue;

    public ComixParser(WebDriver driver, Dictionary<string, string> requestHeaders,
                       FilenameScheme filenameScheme = FilenameScheme.Original) : base(driver, requestHeaders,
        IHtmlParser.GetFilenameScheme<ComixParser>(filenameScheme))
    {
    }

    /// <summary>
    ///     Gets the page images of every chapter of a title (one per chapter number, see
    ///     <see cref="SelectChapters"/>), or of the single chapter a chapter URL points at.
    /// </summary>
    /// <returns>A RipInfo object containing the image links and the directory name</returns>
    public override async Task<RipInfo> Parse(CancellationToken cancellationToken = default)
    {
        var target = ComixUrl.Parse(GivenUrl) ??
                     throw new RipperException($"Not a Comix title or chapter URL: {GivenUrl}");
        _origin = target.Origin;
        Driver.Manage().Timeouts().AsynchronousJavaScript = TimeSpan.FromSeconds(60);
        await PassSiteCheckAsync(force: false, cancellationToken);

        var manga = (await GetAsync<ComixResponse<ComixManga>>($"manga/{target.MangaId}", [], cancellationToken))
            .Result;
        List<(int Id, string Label)> chapters = target.ChapterId is { } chapterId
            ? [(chapterId, target.ChapterLabel!)]
            : SelectChapters(await GetChaptersAsync(target.MangaId, cancellationToken))
              .Select(c => (c.Id, GetChapterLabel(c)))
              .ToList();
        Logger.Debug("Ripping {Count} chapters of {Title}", chapters.Count, manga.Title);

        var images = new List<StringFileLinkWrapper>();
        foreach (var (id, label) in chapters)
        {
            var pages = (await GetAsync<ComixResponse<ComixChapterPagesResult>>($"chapters/{id}",
                [new("v", "0"), new("w", "0")], cancellationToken)).Result.Pages;
            Logger.Debug("Chapter {Label} ({Id}) has {Count} pages", label, id, pages.Items.Count);
            images.AddRange(GetPageLinks(label, pages.Items.Select(p => p.Url), FilenameScheme)
                                .Select(link => (StringFileLinkWrapper)link));
        }

        var dirName = string.IsNullOrWhiteSpace(manga.Title) ? target.MangaId : manga.Title;
        return await RipInfo.FromUrlListAsync(images, dirName, FilenameScheme);
    }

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

    /// <summary>
    ///     One upload per chapter number, oldest chapter first. Like the Mihon extension's deduplication: an upload
    ///     Comix marks official wins, then one from the official group, then the most voted, then the newest.
    /// </summary>
    public static List<ComixChapter> SelectChapters(IEnumerable<ComixChapter> chapters)
    {
        return chapters.GroupBy(c => c.Number)
                       .Select(g => g.OrderByDescending(c => c.IsOfficial)
                                     .ThenByDescending(c => c.Group?.Id == OfficialGroupId)
                                     .ThenByDescending(c => c.Votes)
                                     .ThenByDescending(c => c.Id)
                                     .First())
                       .OrderBy(c => c.Number)
                       .ToList();
    }

    /// <summary>The chapter part of page filenames: <c>12.5</c>, or <c>3-12.5</c> with a volume.</summary>
    public static string GetChapterLabel(ComixChapter chapter)
    {
        var number = chapter.Number.ToString(CultureInfo.InvariantCulture);
        return chapter.Volume > 0 ? $"{chapter.Volume}-{number}" : number;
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
        var response = BrowserFetch(url);
        if (response.Status is >= 200 and < 300)
        {
            NoteBuild(response.BuildId);
            var body = response.EncryptionVersion == EncryptedBodyVersion
                ? key.Decrypt(Deserialize<ComixEncryptedBody>(response.Body, relativePath).E)
                : response.Body;
            return Deserialize<T>(body, relativePath);
        }

        var refusal = TryReadRefusal(response);
        var reason = refusal?.Error ?? refusal?.CodeText;
        if (!retried)
        {
            if (refusal?.Error == CaptchaRequired)
            {
                Logger.Debug("Comix asked for a site check on {Path}", relativePath);
                await PassSiteCheckAsync(force: true, cancellationToken);
                return await GetAsync<T>(relativePath, query, cancellationToken, retried: true);
            }

            if (refusal?.CodeText is { } code && KeyRefusals.Contains(code))
            {
                Logger.Debug("Comix refused the key ({Code}); reading it again", code);
                _key = null;
                return await GetAsync<T>(relativePath, query, cancellationToken, retried: true);
            }

            if (response.Status == 502)
            {
                await Task.Delay(BadGatewayRetryDelay, cancellationToken);
                return await GetAsync<T>(relativePath, query, cancellationToken, retried: true);
            }
        }

        throw new RipperException(
            $"Comix API returned {response.Status} for {relativePath}{(reason is null ? "" : $" ({reason})")}");
    }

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

    private static ComixApiRefusal? TryReadRefusal(FetchResult response)
    {
        if (response.ContentType?.Contains("json", StringComparison.OrdinalIgnoreCase) != true)
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<ComixApiRefusal>(response.Body, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private const string FetchScript = """
        const [url, done] = [arguments[0], arguments[arguments.length - 1]];
        fetch(url, {
            credentials: 'include',
            headers: { 'Accept': 'application/json', 'X-Requested-With': 'XMLHttpRequest', 'X-Rt': '0' }
        }).then(async r => done({
            status: r.status,
            enc: r.headers.get('x-enc'),
            build: r.headers.get('x-build-id'),
            type: r.headers.get('content-type'),
            body: await r.text()
        }), e => done({ status: 0, error: String(e) }));
        """;

    private sealed record FetchResult(int Status, string? EncryptionVersion, string? BuildId, string? ContentType,
                                      string Body);

    /// <summary>Runs a same-origin <c>fetch</c> in the browser, so it goes out with the browser's cookies.</summary>
    private FetchResult BrowserFetch(string url)
    {
        var result = Driver.ExecuteAsyncScript(FetchScript, url) as IDictionary<string, object?> ??
                     throw new RipperException("The Comix fetch script returned nothing");
        var status = Convert.ToInt32(result["status"]);
        if (status == 0)
        {
            throw new RipperException($"Comix API request failed in the browser: {Get(result, "error")}");
        }

        return new FetchResult(status, Get(result, "enc"), Get(result, "build"), Get(result, "type"),
            Get(result, "body") ?? "");
    }

    private static string? Get(IDictionary<string, object?> result, string name) =>
        result.TryGetValue(name, out var value) ? value as string : null;

    #endregion

    #region Site check

    /// <summary>
    ///     Waits for the site's Turnstile check to pass in the browser. With <paramref name="force"/>, opens the
    ///     check even though the current page isn't on it (the API asked for it); otherwise only waits when the
    ///     browser landed on it.
    /// </summary>
    private async Task PassSiteCheckAsync(bool force, CancellationToken cancellationToken)
    {
        if (force)
        {
            Driver.Manage().Cookies.DeleteCookieNamed(WafPassCookie);
            CurrentUrl = _origin + WafChallengePath;
        }
        else if (!IsOnSiteCheck())
        {
            return;
        }

        Logger.Information("Waiting for Comix's site check to pass");
        var deadline = DateTime.UtcNow + SiteCheckTimeout;
        while (!HasSitePass() && (force || IsOnSiteCheck()))
        {
            if (DateTime.UtcNow >= deadline)
            {
                throw new RipperException(WebDriver.IsHeadless
                    ? "Couldn't pass Comix's site check; headless Firefox may fail Turnstile, try with the browser visible"
                    : "Couldn't pass Comix's site check in time");
            }

            await Task.Delay(500, cancellationToken);
        }

        if (IsOnSiteCheck())
        {
            CurrentUrl = _origin + "/";
        }
    }

    private bool IsOnSiteCheck() =>
        Uri.TryCreate(CurrentUrl, UriKind.Absolute, out var uri) && uri.AbsolutePath == WafChallengePath;

    private bool HasSitePass() => Driver.Manage().Cookies.GetCookieNamed(WafPassCookie) is not null;

    #endregion

    #region Key

    /// <summary>
    ///     Finds the site's key object (one with a string <c>kid</c> and a <c>material()</c> returning 1088 bytes) in
    ///     the exports of the <c>apicore</c> module that the page's <c>main</c> bundle imports. Tries
    ///     <c>import()</c> from the WebDriver script first; if the script sandbox doesn't allow it, imports from an
    ///     injected module script and passes the result back through a DOM attribute. The module is already loaded
    ///     by the page, so either way this gets the instance the site itself uses.
    /// </summary>
    private const string KeyScript = """
        const done = arguments[arguments.length - 1];
        const findKey = (mod) => {
            const values = o => { try { return Object.values(o); } catch (e) { return []; } };
            const isKey = v => { try { return !!v && typeof v === 'object' && typeof v.kid === 'string' && typeof v.material === 'function'; } catch (e) { return false; } };
            for (const value of values(mod)) {
                for (const candidate of [value, ...(value && typeof value === 'object' ? values(value) : [])]) {
                    if (!isKey(candidate)) continue;
                    const material = candidate.material();
                    if (material && material.length === 1088) return { kid: candidate.kid, material: Array.from(material) };
                }
            }
            return null;
        };
        const viaModuleScript = (url) => new Promise(resolve => {
            const attr = 'data-nir-comix-key';
            const root = document.documentElement;
            root.removeAttribute(attr);
            const script = document.createElement('script');
            script.type = 'module';
            script.textContent = `import * as m from ${JSON.stringify(url)};`
                + `document.documentElement.setAttribute('${attr}', JSON.stringify((${findKey})(m)));`;
            document.head.appendChild(script);
            const started = Date.now();
            const poll = setInterval(() => {
                const value = root.getAttribute(attr);
                if (value === null && Date.now() - started < 15000) return;
                clearInterval(poll);
                root.removeAttribute(attr);
                script.remove();
                resolve(value ? JSON.parse(value) : null);
            }, 100);
        });
        (async () => {
            const main = document.querySelector("script[src*='/dist/main-']");
            if (!main) return { error: 'no main script on ' + location.href };
            const build = (main.src.match(/\/main-([a-z0-9]+)-/) || [])[1] || null;
            const source = await (await fetch(main.src)).text();
            const name = (source.match(/\.\/(apicore-[\w-]+\.js)/) || [])[1];
            if (!name) return { error: 'no apicore import in ' + main.src };
            const apicore = new URL(name, main.src).href;
            let key;
            try { key = findKey(await import(apicore)); }
            catch (e) { key = await viaModuleScript(apicore); }
            return key ? { kid: key.kid, material: key.material, build } : { error: 'no key object in ' + apicore };
        })().then(done, e => done({ error: String(e) }));
        """;

    private async Task<ComixSiteKey> GetKeyAsync(CancellationToken cancellationToken)
    {
        if (_key is not null)
        {
            return _key;
        }

        if (IsOnSiteCheck() || !CurrentUrl.StartsWith(_origin, StringComparison.OrdinalIgnoreCase))
        {
            CurrentUrl = _origin + "/";
            await PassSiteCheckAsync(force: false, cancellationToken);
        }

        var result = Driver.ExecuteAsyncScript(KeyScript) as IDictionary<string, object?> ??
                     throw new RipperException("The Comix key script returned nothing");
        if (Get(result, "error") is { } error)
        {
            throw new RipperException($"Couldn't read Comix's API key: {error}");
        }

        var kid = Get(result, "kid") ?? throw new RipperException("Comix's API key has no id");
        var material = (result["material"] as ReadOnlyCollection<object> ??
                        throw new RipperException("Comix's API key has no material"))
                       .Select(b => (byte)Convert.ToInt64(b))
                       .ToArray();
        _key = ComixSiteKey.FromMaterial(kid, material);
        _keyBuild = Get(result, "build");
        Logger.Debug("Read Comix key {Kid} from build {Build}", kid, _keyBuild);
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

    [GeneratedRegex(@"^(?:https?://)?(?:www\.)?(?<host>comix\.(?:to|ws))/title/(?<slug>[^/?#]+)(?:/(?<chapter>\d+)-chapter-(?<label>[^/?#]+))?",
        RegexOptions.IgnoreCase)]
    private static partial Regex ComixUrlRegex();
}
