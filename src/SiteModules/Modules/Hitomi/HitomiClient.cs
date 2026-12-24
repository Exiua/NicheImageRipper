using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace NicheImageRipper.SiteModules.Modules.Hitomi;

/// <summary>Image formats hitomi.la serves full-size pages in.</summary>
public enum HitomiImageFormat
{
    Webp,
    Avif,
}

/// <summary>
///     Client for hitomi.la's static gallery data. hitomi has no API: gallery info comes from
///     <c>ltn.{cdn}/galleries/{id}.js</c>, and image URLs are built from each file's hash with the rules in the site's
///     <c>common.js</c> plus the routing table in <c>gg.js</c>, which the site rotates often. The CDN domain
///     (<c>domain2</c> in <c>common.js</c>) is cached for an hour and <c>gg.js</c> for a minute, as the site's own
///     reader does.
/// </summary>
public sealed partial class HitomiClient : IDisposable
{
    public const string DefaultCdnDomain = "gold-usergeneratedcontent.net";
    public const string Referer = "https://hitomi.la/";

    private static readonly TimeSpan CdnDomainLifetime = TimeSpan.FromHours(1);
    private static readonly TimeSpan GgLifetime = TimeSpan.FromMinutes(1);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };

    private readonly HttpClient _httpClient;
    private readonly bool _ownsHttpClient;
    private readonly string? _userAgent;
    private readonly TimeProvider _timeProvider;
    private readonly SemaphoreSlim _lock = new(1, 1);

    private string? _cdnDomain;
    private DateTimeOffset _cdnDomainFetchedAt;
    private HitomiGg? _gg;
    private DateTimeOffset _ggFetchedAt;

    /// <param name="httpClient">Client to send requests with; a new one, disposed with this client, when null.</param>
    /// <param name="userAgent">User-Agent for every request; the HTTP client's default when null.</param>
    /// <param name="timeProvider">Clock for the caches; the system clock when null.</param>
    public HitomiClient(HttpClient? httpClient = null, string? userAgent = null, TimeProvider? timeProvider = null)
    {
        _ownsHttpClient = httpClient is null;
        _httpClient = httpClient ?? new HttpClient();
        _userAgent = userAgent;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    ///     The CDN domain from <c>common.js</c>, cached for an hour. Falls back to the last known domain, or
    ///     <see cref="DefaultCdnDomain"/>, when it can't be fetched.
    /// </summary>
    public async Task<string> GetCdnDomainAsync(CancellationToken cancellationToken = default)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            return await GetCdnDomainLockedAsync(cancellationToken);
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>The image routing table from <c>gg.js</c>, cached for a minute.</summary>
    public async Task<HitomiGg> GetGgAsync(CancellationToken cancellationToken = default)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            var now = _timeProvider.GetUtcNow();
            if (_gg is not null && now - _ggFetchedAt < GgLifetime)
            {
                return _gg;
            }

            var domain = await GetCdnDomainLockedAsync(cancellationToken);
            var unixMs = now.ToUnixTimeMilliseconds();
            var script = await GetStringAsync($"https://ltn.{domain}/gg.js?_={unixMs}", cancellationToken);
            _gg = HitomiGg.Parse(script);
            _ggFetchedAt = now;
            return _gg;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>Gets a gallery's info from <c>galleries/{id}.js</c>.</summary>
    /// <exception cref="HttpRequestException">The gallery doesn't exist or the request failed.</exception>
    public async Task<HitomiGallery> GetGalleryAsync(int galleryId, CancellationToken cancellationToken = default)
    {
        var domain = await GetCdnDomainAsync(cancellationToken);
        var script = await GetStringAsync($"https://ltn.{domain}/galleries/{galleryId}.js", cancellationToken);
        return ParseGallery(script);
    }

    /// <summary>The full-size URL of a page in the given format, with the current routing table.</summary>
    public async Task<string> GetImageUrlAsync(HitomiFile file, HitomiImageFormat format = HitomiImageFormat.Webp,
                                               CancellationToken cancellationToken = default)
    {
        var gg = await GetGgAsync(cancellationToken);
        return GetImageUrl(await GetCdnDomainAsync(cancellationToken), gg, file.Hash, format);
    }

    /// <summary>The URL of a page's small avif thumbnail, with the current routing table.</summary>
    public async Task<string> GetThumbnailUrlAsync(HitomiFile file, CancellationToken cancellationToken = default)
    {
        var gg = await GetGgAsync(cancellationToken);
        return GetThumbnailUrl(await GetCdnDomainAsync(cancellationToken), gg, file.Hash);
    }

    #region URL rules (common.js)

    /// <summary>
    ///     The number gg.js routes an image by: the hash's last character followed by the two before it, as hex.
    /// </summary>
    public static int ImageIdFromHash(string hash)
    {
        if (hash.Length < 3)
        {
            throw new ArgumentException($"Image hash is too short: {hash}", nameof(hash));
        }

        return int.Parse(hash[^1] + hash[^3..^1], NumberStyles.HexNumber);
    }

    /// <summary>
    ///     <c>https://{w|a}{1 + gg.m(id)}.{domain}/{gg.b}{id}/{hash}.{webp|avif}</c>. The <c>aa</c>/<c>ba</c> hosts the
    ///     reader script builds for its <c>&lt;source&gt;</c> elements don't resolve; these do.
    /// </summary>
    public static string GetImageUrl(string cdnDomain, HitomiGg gg, string hash, HitomiImageFormat format)
    {
        var imageId = ImageIdFromHash(hash);
        var (prefix, extension) = format switch
        {
            HitomiImageFormat.Webp => ('w', "webp"),
            HitomiImageFormat.Avif => ('a', "avif"),
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, null),
        };
        return $"https://{prefix}{1 + gg.Offset(imageId)}.{cdnDomain}/{gg.PathPrefix}/{imageId}/{hash}.{extension}";
    }

    /// <summary><c>https://{a + gg.m(id)}tn.{domain}/avifsmalltn/{last}/{two before last}/{hash}.avif</c>.</summary>
    public static string GetThumbnailUrl(string cdnDomain, HitomiGg gg, string hash)
    {
        var imageId = ImageIdFromHash(hash);
        var subdomain = (char)('a' + gg.Offset(imageId));
        return $"https://{subdomain}tn.{cdnDomain}/avifsmalltn/{hash[^1]}/{hash[^3..^1]}/{hash}.avif";
    }

    #endregion

    #region Parsing

    /// <summary>The CDN domain (<c>const domain2 = '...'</c>) in <c>common.js</c>, or null when it has none.</summary>
    public static string? ParseCdnDomain(string commonJs)
    {
        var match = CdnDomainRegex().Match(commonJs);
        return match.Success ? match.Groups[1].Value : null;
    }

    /// <summary>Parses the body of <c>galleries/{id}.js</c> (<c>var galleryinfo = {...}</c>).</summary>
    public static HitomiGallery ParseGallery(string galleryJs)
    {
        var start = galleryJs.IndexOf('{');
        var end = galleryJs.LastIndexOf('}');
        if (start < 0 || end < start)
        {
            throw new FormatException("hitomi gallery info has no JSON object");
        }

        return JsonSerializer.Deserialize<HitomiGallery>(galleryJs.AsSpan(start, end - start + 1), JsonOptions)
               ?? throw new FormatException("hitomi gallery info is empty");
    }

    /// <summary>
    ///     The gallery id in a hitomi URL: the number before <c>.html</c> in gallery and reader pages, e.g.
    ///     <c>/doujinshi/some-title-english-123456.html</c> or <c>/reader/123456.html#3</c>.
    /// </summary>
    public static int? GetGalleryId(string url)
    {
        var match = GalleryIdRegex().Match(url);
        return match.Success && int.TryParse(match.Groups[1].Value, out var id) ? id : null;
    }

    #endregion

    private async Task<string> GetCdnDomainLockedAsync(CancellationToken cancellationToken)
    {
        var now = _timeProvider.GetUtcNow();
        if (_cdnDomain is not null && now - _cdnDomainFetchedAt < CdnDomainLifetime)
        {
            return _cdnDomain;
        }

        // hitomi.la/common.js is an outdated copy without domain2; the CDN serves the current one
        try
        {
            var commonJs = await GetStringAsync($"https://ltn.{_cdnDomain ?? DefaultCdnDomain}/common.js",
                cancellationToken);
            _cdnDomain = ParseCdnDomain(commonJs) ?? _cdnDomain ?? DefaultCdnDomain;
            _cdnDomainFetchedAt = now;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException
                                  && !cancellationToken.IsCancellationRequested)
        {
            _cdnDomain ??= DefaultCdnDomain;
        }

        return _cdnDomain;
    }

    private async Task<string> GetStringAsync(string url, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Referrer = new Uri(Referer);
        if (_userAgent is not null)
        {
            request.Headers.TryAddWithoutValidation("User-Agent", _userAgent);
        }

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(cancellationToken);
    }

    public void Dispose()
    {
        _lock.Dispose();
        if (_ownsHttpClient)
        {
            _httpClient.Dispose();
        }
    }

    [GeneratedRegex(@"domain2\s*=\s*['""]([^'""]+)['""]")]
    private static partial Regex CdnDomainRegex();

    [GeneratedRegex(@"hitomi\.la/(?:[^?#]*[/-])?(\d+)\.html", RegexOptions.IgnoreCase)]
    private static partial Regex GalleryIdRegex();
}

/// <summary>
///     The routing table from <c>gg.js</c>: <c>gg.m(id)</c> picks the subdomain offset for an image id, and
///     <c>gg.b</c> is the path prefix full-size images sit under.
/// </summary>
public sealed partial class HitomiGg
{
    public required int DefaultOffset { get; init; }
    public required IReadOnlyDictionary<int, int> Offsets { get; init; }

    /// <summary><c>gg.b</c> without its slashes, e.g. <c>1798081201</c>.</summary>
    public required string PathPrefix { get; init; }

    public int Offset(int imageId) => Offsets.GetValueOrDefault(imageId, DefaultOffset);

    /// <summary>
    ///     Parses <c>gg.js</c>. <c>gg.m</c> is a switch whose runs of <c>case N:</c> labels each end in
    ///     <c>o = M; break;</c>; <c>if (g === N) o = M</c> forms are read too, in case the site switches back to them.
    /// </summary>
    public static HitomiGg Parse(string script)
    {
        var offsets = new Dictionary<int, int>();
        var pending = new List<int>();
        foreach (Match match in CaseRegex().Matches(script))
        {
            pending.Add(int.Parse(match.Groups[1].Value));
            if (match.Groups[2].Success)
            {
                var offset = int.Parse(match.Groups[2].Value);
                foreach (var id in pending)
                {
                    offsets[id] = offset;
                }

                pending.Clear();
            }
        }

        foreach (Match match in IfRegex().Matches(script))
        {
            offsets[int.Parse(match.Groups[1].Value)] = int.Parse(match.Groups[2].Value);
        }

        var defaultMatch = DefaultRegex().Match(script);
        var prefixMatch = PathPrefixRegex().Match(script);
        if (!prefixMatch.Success)
        {
            throw new FormatException("hitomi gg.js has no path prefix (gg.b)");
        }

        return new HitomiGg
        {
            DefaultOffset = defaultMatch.Success ? int.Parse(defaultMatch.Groups[1].Value) : 0,
            Offsets = offsets,
            PathPrefix = prefixMatch.Groups[1].Value.Trim('/'),
        };
    }

    [GeneratedRegex(@"case\s+(\d+):(?:\s*o\s*=\s*(\d+))?")]
    private static partial Regex CaseRegex();

    [GeneratedRegex(@"if\s*\(\s*g\s*===?\s*(\d+)\s*\)[\s{]*o\s*=\s*(\d+)")]
    private static partial Regex IfRegex();

    [GeneratedRegex(@"(?:var\s|default:)\s*o\s*=\s*(\d+)")]
    private static partial Regex DefaultRegex();

    [GeneratedRegex(@"\bb:\s*['""]([^'""]+)['""]")]
    private static partial Regex PathPrefixRegex();
}

public sealed class HitomiGallery
{
    [JsonPropertyName("id")]
    public int Id { get; init; }

    [JsonPropertyName("title")]
    public string Title { get; init; } = "";

    [JsonPropertyName("japanese_title")]
    public string? JapaneseTitle { get; init; }

    /// <summary>doujinshi, manga, artistcg, gamecg, imageset or anime.</summary>
    [JsonPropertyName("type")]
    public string? Type { get; init; }

    /// <summary>Language name in English, e.g. <c>japanese</c>.</summary>
    [JsonPropertyName("language")]
    public string? Language { get; init; }

    [JsonPropertyName("language_localname")]
    public string? LanguageLocalName { get; init; }

    /// <summary>Upload date as hitomi writes it, e.g. <c>2016-11-26 18:46:00-06</c>; see <see cref="UploadDate"/>.</summary>
    [JsonPropertyName("date")]
    public string? Date { get; init; }

    [JsonPropertyName("galleryurl")]
    public string? GalleryUrl { get; init; }

    [JsonPropertyName("tags")]
    public List<HitomiTag>? Tags { get; init; }

    [JsonPropertyName("artists")]
    public List<HitomiArtist>? Artists { get; init; }

    [JsonPropertyName("groups")]
    public List<HitomiGroup>? Groups { get; init; }

    [JsonPropertyName("parodys")]
    public List<HitomiParody>? Parodies { get; init; }

    [JsonPropertyName("characters")]
    public List<HitomiCharacter>? Characters { get; init; }

    [JsonPropertyName("files")]
    public List<HitomiFile> Files { get; init; } = [];

    /// <summary><see cref="Date"/> parsed; null when missing or unreadable.</summary>
    [JsonIgnore]
    public DateTimeOffset? UploadDate
    {
        get
        {
            if (string.IsNullOrWhiteSpace(Date))
            {
                return null;
            }

            // The offset is hours only ("-06"), which DateTimeOffset won't read without minutes
            var date = Date.Trim();
            if (date.Length >= 3 && date[^3] is '+' or '-' && char.IsAsciiDigit(date[^2]) && char.IsAsciiDigit(date[^1]))
            {
                date += ":00";
            }

            return DateTimeOffset.TryParse(date, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
                ? parsed
                : null;
        }
    }

    [JsonIgnore]
    public string Url => $"https://hitomi.la/galleries/{Id}.html";
}

public sealed class HitomiTag
{
    [JsonPropertyName("tag")]
    public string Name { get; init; } = "";

    [JsonPropertyName("female")]
    [JsonConverter(typeof(LooseBoolConverter))]
    public bool Female { get; init; }

    [JsonPropertyName("male")]
    [JsonConverter(typeof(LooseBoolConverter))]
    public bool Male { get; init; }

    /// <summary>The tag's namespace as hitomi shows it: <c>female</c>, <c>male</c> or <c>tag</c>.</summary>
    [JsonIgnore]
    public string Namespace => Female ? "female" : Male ? "male" : "tag";

    public override string ToString() => Female || Male ? $"{Namespace}:{Name}" : Name;
}

public sealed record HitomiArtist([property: JsonPropertyName("artist")] string Name);

public sealed record HitomiGroup([property: JsonPropertyName("group")] string Name);

public sealed record HitomiParody([property: JsonPropertyName("parody")] string Name);

public sealed record HitomiCharacter([property: JsonPropertyName("character")] string Name);

public sealed class HitomiFile
{
    [JsonPropertyName("hash")]
    public string Hash { get; init; } = "";

    /// <summary>The original filename, e.g. <c>01.jpg</c>; the original itself isn't served.</summary>
    [JsonPropertyName("name")]
    public string Name { get; init; } = "";

    [JsonPropertyName("width")]
    public int Width { get; init; }

    [JsonPropertyName("height")]
    public int Height { get; init; }

    /// <summary>Often missing even though the webp is served, so don't rely on it.</summary>
    [JsonPropertyName("haswebp")]
    [JsonConverter(typeof(LooseBoolConverter))]
    public bool HasWebp { get; init; }

    [JsonPropertyName("hasavif")]
    [JsonConverter(typeof(LooseBoolConverter))]
    public bool HasAvif { get; init; }
}

/// <summary>Reads hitomi's flags, which come as <c>1</c>, <c>"1"</c>, <c>""</c>, <c>0</c>, booleans or null.</summary>
internal sealed class LooseBoolConverter : JsonConverter<bool>
{
    public override bool HandleNull => true;

    public override bool Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType switch
        {
            JsonTokenType.True => true,
            JsonTokenType.Number => reader.TryGetInt64(out var number) && number != 0,
            JsonTokenType.String => reader.GetString() is { Length: > 0 } text && text != "0" &&
                                    !text.Equals("false", StringComparison.OrdinalIgnoreCase),
            _ => false,
        };

    public override void Write(Utf8JsonWriter writer, bool value, JsonSerializerOptions options) =>
        writer.WriteBooleanValue(value);
}
