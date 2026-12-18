using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using FantiaApiClient.Models;
using FantiaApiClient.Models.Exceptions;
using Serilog;
using ILogger = Serilog.ILogger;

namespace FantiaApiClient;

/// <summary>
/// Client for Fantia's web API. Authenticates with the <c>_session_id</c> cookie, so it sees whatever the
/// account can access.
/// </summary>
/// <remarks>
/// JSON endpoints under <c>/api/v1</c> require the page's CSRF token in <c>X-CSRF-Token</c> plus
/// <c>X-Requested-With: XMLHttpRequest</c>. The token is scraped from a page's <c>csrf-token</c> meta tag, cached,
/// and refreshed once if a request is rejected.
/// <para>
/// Requests are spaced at least <c>requestInterval</c> apart, and a 429 Too Many Requests is retried after the
/// server's Retry-After (or an exponential backoff when it sends none).
/// </para>
/// </remarks>
public partial class FantiaClient : IDisposable
{
    public const string BaseUrl = "https://fantia.jp";

    private const string UserAgent =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    /// <summary>
    /// Default retries per request. Fantia sends no Retry-After and its limit can outlast several minutes, so with the
    /// default 5 minute cap this waits about half an hour before giving up.
    /// </summary>
    public const int DefaultMaxRateLimitRetries = 10;

    /// <summary>Default gap between requests; Fantia starts returning 429s after a few hundred rapid requests.</summary>
    public static readonly TimeSpan DefaultRequestInterval = TimeSpan.FromSeconds(1);

    /// <summary>Default upper bound on a single backoff, so a huge Retry-After can't stall a caller indefinitely.</summary>
    public static readonly TimeSpan DefaultMaxBackoff = TimeSpan.FromMinutes(5);

    /// <summary>Backoff after a 429 that came without Retry-After, doubled on each retry.</summary>
    private static readonly TimeSpan FallbackBackoff = TimeSpan.FromSeconds(10);

    /// <summary>Ceiling for the request interval, which doubles after every 429 so the limit isn't hit again.</summary>
    private static readonly TimeSpan MaxRequestInterval = TimeSpan.FromSeconds(10);

    /// <summary>Default number of requests in a row without a 429 before a slowed-down interval is halved.</summary>
    public const int DefaultSpeedUpAfter = 50;

    private readonly ILogger _logger = Log.ForContext<FantiaClient>();
    private readonly HttpClient _httpClient;
    private readonly SemaphoreSlim _csrfLock = new(1, 1);
    private readonly SemaphoreSlim _paceLock = new(1, 1);
    private readonly int _maxRateLimitRetries;
    private readonly TimeSpan _maxBackoff;
    private readonly TimeSpan _baseInterval;
    private readonly int _speedUpAfter;

    private string? _csrfToken;
    private TimeSpan _requestInterval;
    private int _successStreak;
    private DateTimeOffset _nextRequestAt = DateTimeOffset.MinValue;
    private bool _disposed;

    /// <param name="sessionId">Value of the <c>_session_id</c> cookie. Pass null/empty for anonymous access.</param>
    /// <param name="loginSecureId">Value of the <c>login_secure_id</c> cookie, if the account has one.</param>
    /// <param name="maxRateLimitRetries">
    /// How many times to retry a request that got 429 Too Many Requests before throwing a
    /// <see cref="FantiaClientException"/> with <see cref="HttpStatusCode.TooManyRequests"/>.
    /// </param>
    /// <param name="maxBackoff">
    /// Longest wait after a 429 (default <see cref="DefaultMaxBackoff"/>). <see cref="TimeSpan.Zero"/> retries
    /// without waiting beyond the normal request interval.
    /// </param>
    /// <param name="requestInterval">
    /// Starting gap between requests (default <see cref="DefaultRequestInterval"/>). It doubles after each 429, up to
    /// 10 seconds (or the starting gap, if that's longer).
    /// </param>
    /// <param name="speedUpAfter">
    /// After this many requests in a row without a 429 (default <see cref="DefaultSpeedUpAfter"/>), a slowed-down gap
    /// is halved, back towards <paramref name="requestInterval"/>. 0 never speeds back up.
    /// </param>
    public FantiaClient(string? sessionId, string? loginSecureId = null,
                        int maxRateLimitRetries = DefaultMaxRateLimitRetries, TimeSpan? maxBackoff = null,
                        TimeSpan? requestInterval = null, int speedUpAfter = DefaultSpeedUpAfter)
        : this(CreateHandler(sessionId, loginSecureId), maxRateLimitRetries, maxBackoff, requestInterval, speedUpAfter)
    {
    }

    internal FantiaClient(HttpMessageHandler handler, int maxRateLimitRetries, TimeSpan? maxBackoff,
                          TimeSpan? requestInterval, int speedUpAfter)
    {
        _maxRateLimitRetries = Math.Max(0, maxRateLimitRetries);
        _maxBackoff = maxBackoff ?? DefaultMaxBackoff;
        _baseInterval = requestInterval ?? DefaultRequestInterval;
        if (_baseInterval < TimeSpan.Zero)
        {
            _baseInterval = TimeSpan.Zero;
        }
        _requestInterval = _baseInterval;
        _speedUpAfter = Math.Max(0, speedUpAfter);
        _httpClient = new HttpClient(handler) { BaseAddress = new Uri(BaseUrl) };
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        _httpClient.DefaultRequestHeaders.AcceptLanguage.ParseAdd("ja,en;q=0.8");
    }

    private static HttpClientHandler CreateHandler(string? sessionId, string? loginSecureId)
    {
        var cookies = new CookieContainer();
        // Age-confirmation flag; without it adult pages redirect to the age gate.
        cookies.Add(new Cookie("_f_age_c_1", "1", "/", "fantia.jp"));
        if (!string.IsNullOrWhiteSpace(sessionId))
        {
            cookies.Add(new Cookie("_session_id", sessionId, "/", "fantia.jp"));
        }

        if (!string.IsNullOrWhiteSpace(loginSecureId))
        {
            cookies.Add(new Cookie("login_secure_id", loginSecureId, "/", "fantia.jp"));
        }

        return new HttpClientHandler
        {
            CookieContainer = cookies,
            UseCookies = true,
            AutomaticDecompression = DecompressionMethods.All
        };
    }

    #region Posts

    public async Task<Post> GetPost(long postId, CancellationToken cancellationToken = default)
    {
        var response = await GetApiAsync<PostResponse>($"/api/v1/posts/{postId}", cancellationToken);
        return response.Post ?? throw new FantiaClientException($"Post {postId} missing from response.");
    }

    /// <summary>
    /// Enumerates the IDs of every post in a fanclub, newest first, by paging through the fanclub's post list page
    /// (the site has no public JSON listing endpoint).
    /// </summary>
    public async IAsyncEnumerable<long> GetPostIds(long fanclubId,
                                                   [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var seen = new HashSet<long>();
        for (var page = 1;; page++)
        {
            var html = await GetPageAsync($"/fanclubs/{fanclubId}/posts?page={page}&q%5Bs%5D=newer",
                cancellationToken);
            var found = 0;
            foreach (Match match in PostLinkRegex().Matches(html))
            {
                var id = long.Parse(match.Groups[1].Value);
                if (seen.Add(id))
                {
                    found++;
                    yield return id;
                }
            }

            _logger.Debug("Fanclub {FanclubId} page {Page}: {Count} new posts", fanclubId, page, found);
            if (found == 0)
            {
                yield break;
            }
        }
    }

    /// <summary>Enumerates every post of a fanclub with full details. One API request per post.</summary>
    public async IAsyncEnumerable<Post> GetPosts(long fanclubId,
                                                 [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await foreach (var id in GetPostIds(fanclubId, cancellationToken))
        {
            yield return await GetPost(id, cancellationToken);
        }
    }

    #endregion

    #region Fanclubs

    public async Task<Fanclub> GetFanclub(long fanclubId, CancellationToken cancellationToken = default)
    {
        var response = await GetApiAsync<FanclubResponse>($"/api/v1/fanclubs/{fanclubId}", cancellationToken);
        return response.Fanclub ?? throw new FantiaClientException($"Fanclub {fanclubId} missing from response.");
    }

    /// <summary>IDs of the fanclubs the logged-in user has joined.</summary>
    public async Task<List<long>> GetJoinedFanclubIds(CancellationToken cancellationToken = default)
    {
        var response = await GetApiAsync<JoinedFanclubsResponse>("/api/v1/me/fanclubs", cancellationToken);
        return response.FanclubIds;
    }

    #endregion

    #region Products

    /// <summary>Page count and options for a purchased product content opened in the online viewer.</summary>
    public Task<ViewerContentSummaryResponse> GetProductViewerSummary(long productContentId,
                                                                      CancellationToken cancellationToken = default) =>
        GetApiAsync<ViewerContentSummaryResponse>(
            $"/api/v1/product_contents/{productContentId}/viewer_content_summary", cancellationToken);

    /// <summary>A slice of pages for a product content in the online viewer (the site requests 20 at a time).</summary>
    public Task<ViewerContentPagesResponse> GetProductViewerPages(long productContentId, int limit, int offset,
                                                                  CancellationToken cancellationToken = default) =>
        GetApiAsync<ViewerContentPagesResponse>(
            $"/api/v1/product_contents/{productContentId}/viewer_content_pages?limit={limit}&offset={offset}",
            cancellationToken);

    #endregion

    #region Downloads

    /// <summary>
    /// Starts an authenticated GET for a file, e.g. a <see cref="PostContent.DownloadUri"/> (which redirects to a
    /// signed CDN URL). The response is returned after headers are read; the caller owns and must dispose it.
    /// </summary>
    public async Task<HttpResponseMessage> GetFileAsync(string url, CancellationToken cancellationToken = default)
    {
        var absoluteUrl = ToAbsoluteUrl(url);
        var response = await SendAsync(() => new HttpRequestMessage(HttpMethod.Get, absoluteUrl),
            HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var status = response.StatusCode;
            response.Dispose();
            throw new FantiaClientException($"Download of {url} failed with {(int)status} {status}.", status);
        }

        return response;
    }

    /// <summary>Turns a site-relative path such as <c>/posts/1/download/2</c> into an absolute URL.</summary>
    public static string ToAbsoluteUrl(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out _) ? url : BaseUrl + (url.StartsWith('/') ? url : "/" + url);

    #endregion

    #region URL helpers

    public static bool TryParsePostId(string url, out long postId) => TryParseId(PostUrlRegex(), url, out postId);

    public static bool TryParseFanclubId(string url, out long fanclubId) =>
        TryParseId(FanclubUrlRegex(), url, out fanclubId);

    private static bool TryParseId(Regex regex, string url, out long id)
    {
        var match = regex.Match(url);
        id = 0;
        return match.Success && long.TryParse(match.Groups[1].Value, out id);
    }

    #endregion

    #region Plumbing

    private async Task<T> GetApiAsync<T>(string path, CancellationToken cancellationToken)
    {
        for (var attempt = 0;; attempt++)
        {
            var token = await GetCsrfToken(forceRefresh: attempt > 0, cancellationToken);
            using var response = await SendAsync(() =>
            {
                var request = new HttpRequestMessage(HttpMethod.Get, path);
                request.Headers.Add("X-CSRF-Token", token);
                request.Headers.Add("X-Requested-With", "XMLHttpRequest");
                request.Headers.Accept.ParseAdd("application/json, text/plain, */*");
                request.Headers.Referrer = new Uri(BaseUrl + "/");
                return request;
            }, HttpCompletionOption.ResponseContentRead, cancellationToken);
            if (attempt == 0 && response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                    or HttpStatusCode.UnprocessableEntity)
            {
                _logger.Debug("{Path} returned {StatusCode}; refreshing CSRF token and retrying", path,
                    response.StatusCode);
                continue;
            }

            if (!response.IsSuccessStatusCode)
            {
                _logger.Warning("{Path} returned {StatusCode}", path, response.StatusCode);
                throw new FantiaClientException(
                    $"Request to {path} failed with {(int)response.StatusCode} {response.StatusCode}.",
                    response.StatusCode);
            }

            var content = await response.Content.ReadFromJsonAsync<T>(cancellationToken);
            return content ?? throw new FantiaClientException($"Response from {path} was empty.");
        }
    }

    private async Task<string> GetPageAsync(string path, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(() => new HttpRequestMessage(HttpMethod.Get, path),
            HttpCompletionOption.ResponseContentRead, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            _logger.Warning("{Path} returned {StatusCode}", path, response.StatusCode);
            throw new FantiaClientException(
                $"Request to {path} failed with {(int)response.StatusCode} {response.StatusCode}.",
                response.StatusCode);
        }

        var html = await response.Content.ReadAsStringAsync(cancellationToken);
        CaptureCsrfToken(html);
        return html;
    }

    /// <summary>
    /// Sends a request built by <paramref name="createRequest"/> (called again for each retry, as a request can only
    /// be sent once), pacing requests and retrying 429s. Once retries are exhausted, throws a
    /// <see cref="FantiaClientException"/>; any other status is returned for the caller to handle.
    /// </summary>
    private async Task<HttpResponseMessage> SendAsync(Func<HttpRequestMessage> createRequest,
                                                      HttpCompletionOption completionOption,
                                                      CancellationToken cancellationToken)
    {
        for (var attempt = 0;; attempt++)
        {
            await WaitForTurn(cancellationToken);
            using var request = createRequest();
            var response = await _httpClient.SendAsync(request, completionOption, cancellationToken);
            if (response.StatusCode != HttpStatusCode.TooManyRequests)
            {
                SpeedUpAfterStreak();
                return response;
            }

            var retryAfter = GetRetryAfter(response);
            response.Dispose();
            SlowDown();
            var backoff = GetBackoff(retryAfter, attempt);
            if (attempt >= _maxRateLimitRetries)
            {
                _logger.Warning("{Url} is still rate limited after {Retries} retries", request.RequestUri,
                    _maxRateLimitRetries);
                throw new FantiaClientException(
                    $"Rate limited by Fantia on {request.RequestUri} after {_maxRateLimitRetries} retries.",
                    HttpStatusCode.TooManyRequests);
            }

            _logger.Warning("{Url} returned TooManyRequests; waiting {Backoff} before retry {Retry} of {MaxRetries}",
                request.RequestUri, backoff, attempt + 1, _maxRateLimitRetries);
            PushBackRequests(backoff);
        }
    }

    /// <summary>Waits until <see cref="_requestInterval"/> has passed since the previous request.</summary>
    private async Task WaitForTurn(CancellationToken cancellationToken)
    {
        await _paceLock.WaitAsync(cancellationToken);
        try
        {
            var wait = _nextRequestAt - DateTimeOffset.UtcNow;
            if (wait > TimeSpan.Zero)
            {
                await Task.Delay(wait, cancellationToken);
            }

            _nextRequestAt = DateTimeOffset.UtcNow + _requestInterval;
        }
        finally
        {
            _paceLock.Release();
        }
    }

    /// <summary>Doubles the gap between requests (up to <see cref="MaxRequestInterval"/>) after a 429.</summary>
    private void SlowDown()
    {
        _successStreak = 0;
        var slower = _requestInterval < DefaultRequestInterval ? DefaultRequestInterval : _requestInterval * 2;
        var ceiling = _baseInterval > MaxRequestInterval ? _baseInterval : MaxRequestInterval;
        if (slower > ceiling)
        {
            slower = ceiling;
        }

        if (slower != _requestInterval)
        {
            _logger.Information("Slowing Fantia requests to one every {Interval}", slower);
            _requestInterval = slower;
        }
    }

    /// <summary>
    /// Halves a slowed-down gap (not below the starting one) once <see cref="_speedUpAfter"/> requests in a row got
    /// through, so one 429 doesn't slow down the rest of a long rip.
    /// </summary>
    private void SpeedUpAfterStreak()
    {
        if (_speedUpAfter == 0 || _requestInterval <= _baseInterval || ++_successStreak < _speedUpAfter)
        {
            return;
        }

        _successStreak = 0;
        var faster = _requestInterval / 2;
        _requestInterval = faster < _baseInterval ? _baseInterval : faster;
        _logger.Information("No rate limits for {Count} requests; speeding Fantia requests up to one every {Interval}",
            _speedUpAfter, _requestInterval);
    }

    /// <summary>
    /// Holds back every request (not only the one that was limited) for <paramref name="backoff"/>; the wait happens
    /// in <see cref="WaitForTurn"/>.
    /// </summary>
    private void PushBackRequests(TimeSpan backoff)
    {
        var resumeAt = DateTimeOffset.UtcNow + backoff;
        if (resumeAt > _nextRequestAt)
        {
            _nextRequestAt = resumeAt;
        }
    }

    private static TimeSpan? GetRetryAfter(HttpResponseMessage response) =>
        response.Headers.RetryAfter switch
        {
            { Delta: { } delta } => delta,
            { Date: { } date } => date - DateTimeOffset.UtcNow,
            _ => null,
        };

    /// <summary>The server's Retry-After when it sends one, otherwise exponential backoff; capped at the max.</summary>
    private TimeSpan GetBackoff(TimeSpan? retryAfter, int attempt)
    {
        if (_maxBackoff <= TimeSpan.Zero)
        {
            return TimeSpan.Zero;
        }

        var backoff = retryAfter is { } requested && requested > TimeSpan.Zero
            ? requested
            : FallbackBackoff * Math.Pow(2, attempt);
        return backoff > _maxBackoff ? _maxBackoff : backoff;
    }

    private async Task<string> GetCsrfToken(bool forceRefresh, CancellationToken cancellationToken)
    {
        if (!forceRefresh && _csrfToken is not null)
        {
            return _csrfToken;
        }

        await _csrfLock.WaitAsync(cancellationToken);
        try
        {
            if (!forceRefresh && _csrfToken is not null)
            {
                return _csrfToken;
            }

            _csrfToken = null;
            await GetPageAsync("/", cancellationToken);
            return _csrfToken ?? throw new FantiaClientException("Could not find a CSRF token on the Fantia home page.");
        }
        finally
        {
            _csrfLock.Release();
        }
    }

    private void CaptureCsrfToken(string html)
    {
        var match = CsrfTokenRegex().Match(html);
        if (match.Success)
        {
            _csrfToken = WebUtility.HtmlDecode(match.Groups[1].Value);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _httpClient.Dispose();
        _csrfLock.Dispose();
        _paceLock.Dispose();
        GC.SuppressFinalize(this);
    }

    [GeneratedRegex(@"<meta\s+name=""csrf-token""\s+content=""([^""]+)""")]
    private static partial Regex CsrfTokenRegex();

    [GeneratedRegex(@"href=""/posts/(\d+)""")]
    private static partial Regex PostLinkRegex();

    [GeneratedRegex(@"fantia\.jp/posts/(\d+)")]
    private static partial Regex PostUrlRegex();

    [GeneratedRegex(@"fantia\.jp/fanclubs/(\d+)")]
    private static partial Regex FanclubUrlRegex();

    #endregion
}
