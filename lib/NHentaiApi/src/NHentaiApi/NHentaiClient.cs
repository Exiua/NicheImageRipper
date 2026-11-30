using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using NHentaiApi.Models;
using NHentaiApi.Models.Requests;
using NHentaiApi.Models.Responses;

namespace NHentaiApi;

public class NHentaiClient : IDisposable
{
    private const string BaseUrl = "https://nhentai.net/api/v2/";

    public const string DefaultUserAgent = "NHentaiApi/0.2.0 (+https://github.com/Exiua/NicheImageRipper)";

    private readonly HttpClient _httpClient;

    private bool _disposed;

    /// <param name="apiKey">
    /// API key from the nhentai account settings. Without one, only public endpoints work, at lower rate limits.
    /// </param>
    /// <param name="userAgent">The API asks for <c>AppName/version (contact or project URL)</c>.</param>
    public NHentaiClient(string? apiKey = null, string userAgent = DefaultUserAgent)
    {
        _httpClient = new HttpClient { BaseAddress = new Uri(BaseUrl) };
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd(userAgent);
        if (apiKey is not null)
        {
            _httpClient.DefaultRequestHeaders.Add("Authorization", $"Key {apiKey}");
        }
    }

    #region General

    public Task<GetResponse<ApiInfo>> GetApiInfoAsync(CancellationToken cancellationToken = default) =>
        // The root is served without the trailing slash; with it, the API redirects
        SendAsync<ApiInfo>(HttpMethod.Get, BaseUrl.TrimEnd('/'), cancellationToken: cancellationToken);

    /// <summary>
    /// Gets the image and thumbnail servers that gallery media paths are served from.
    /// </summary>
    public Task<GetResponse<CdnConfig>> GetCdnConfigAsync(CancellationToken cancellationToken = default) =>
        SendAsync<CdnConfig>(HttpMethod.Get, "cdn", cancellationToken: cancellationToken);

    /// <summary>
    /// Gets the CDN servers and the current site announcement.
    /// </summary>
    public Task<GetResponse<SiteConfig>> GetConfigAsync(CancellationToken cancellationToken = default) =>
        SendAsync<SiteConfig>(HttpMethod.Get, "config", cancellationToken: cancellationToken);

    #endregion

    #region Galleries

    /// <summary>
    /// Gets galleries, newest first.
    /// </summary>
    public Task<GetResponse<PagedResult<GalleryListItem>>> GetGalleriesAsync(
        int page = 1, int perPage = 25, CancellationToken cancellationToken = default) =>
        SendAsync<PagedResult<GalleryListItem>>(HttpMethod.Get,
            BuildUri("galleries", ("page", page), ("per_page", perPage)), cancellationToken: cancellationToken);

    public Task<GetResponse<PagedResult<GalleryListItem>>> GetGalleriesByTagAsync(
        int tagId, GallerySort sort = GallerySort.Date, int page = 1, int perPage = 25,
        CancellationToken cancellationToken = default) =>
        SendAsync<PagedResult<GalleryListItem>>(HttpMethod.Get,
            BuildUri("galleries/tagged", ("tag_id", tagId), ("sort", sort.ToGallerySort()), ("page", page),
                ("per_page", perPage)), cancellationToken: cancellationToken);

    /// <summary>
    /// Gets today's popular galleries.
    /// </summary>
    public Task<GetResponse<List<GalleryListItem>>> GetPopularGalleriesAsync(
        CancellationToken cancellationToken = default) =>
        SendAsync<List<GalleryListItem>>(HttpMethod.Get, "galleries/popular", cancellationToken: cancellationToken);

    public Task<GetResponse<RandomGallery>> GetRandomGalleryAsync(CancellationToken cancellationToken = default) =>
        SendAsync<RandomGallery>(HttpMethod.Get, "galleries/random", cancellationToken: cancellationToken);

    public Task<GetResponse<Gallery>> GetGalleryAsync(int galleryId, GalleryIncludes includes = GalleryIncludes.None,
                                                      CancellationToken cancellationToken = default) =>
        SendAsync<Gallery>(HttpMethod.Get,
            BuildUri($"galleries/{galleryId}",
                ("include", includes == GalleryIncludes.None ? null : includes.ToGalleryIncludes())),
            cancellationToken: cancellationToken);

    public Task<GetResponse<List<GalleryListItem>>> GetRelatedGalleriesAsync(
        int galleryId, CancellationToken cancellationToken = default) =>
        GetResultListAsync<GalleryListItem>($"galleries/{galleryId}/related", cancellationToken);

    /// <summary>
    /// Checks whether a gallery is in the authenticated user's favorites.
    /// </summary>
    public Task<GetResponse<FavoriteStatus>> GetFavoriteStatusAsync(
        int galleryId, CancellationToken cancellationToken = default) =>
        SendAsync<FavoriteStatus>(HttpMethod.Get, $"galleries/{galleryId}/favorite",
            cancellationToken: cancellationToken);

    public Task<GetResponse<FavoriteStatus>> AddFavoriteAsync(
        int galleryId, CancellationToken cancellationToken = default) =>
        SendAsync<FavoriteStatus>(HttpMethod.Post, $"galleries/{galleryId}/favorite",
            cancellationToken: cancellationToken);

    public Task<GetResponse<FavoriteStatus>> RemoveFavoriteAsync(
        int galleryId, CancellationToken cancellationToken = default) =>
        SendAsync<FavoriteStatus>(HttpMethod.Delete, $"galleries/{galleryId}/favorite",
            cancellationToken: cancellationToken);

    /// <summary>
    /// Gets a short-lived URL for the gallery as an archive or torrent. Fetch it before it expires.
    /// </summary>
    public Task<GetResponse<GalleryDownloadUrl>> GetGalleryDownloadAsync(
        int galleryId, GalleryFormat format = GalleryFormat.Cbz, CancellationToken cancellationToken = default) =>
        SendAsync<GalleryDownloadUrl>(HttpMethod.Post,
            BuildUri($"galleries/{galleryId}/download", ("format", format.ToGalleryFormat())),
            cancellationToken: cancellationToken);

    #endregion

    #region Gallery tag suggestions

    /// <summary>
    /// Lists the tag-change proposals on a gallery.
    /// </summary>
    /// <param name="tier">all, trending, active, declined, hidden, mine, or history.</param>
    public Task<GetResponse<PagedResult<GallerySuggestion>>> GetGallerySuggestionsAsync(
        int galleryId, string tier = "all", int limit = 20, CancellationToken cancellationToken = default) =>
        SendAsync<PagedResult<GallerySuggestion>>(HttpMethod.Get,
            BuildUri($"galleries/{galleryId}/suggestions", ("tier", tier), ("limit", limit)),
            cancellationToken: cancellationToken);

    /// <summary>
    /// Lists pending tag-change suggestions across all galleries.
    /// </summary>
    /// <param name="action">add or remove; null for both.</param>
    /// <param name="sortBy">starvation, voters, score, gallery_age, or created_at.</param>
    public Task<GetResponse<PagedResult<BacklogRow>>> GetSuggestionBacklogAsync(
        int page = 1, int perPage = 20, int? tagId = null, string? action = null, string sortBy = "starvation",
        SortDirection sort = SortDirection.Ascending, CancellationToken cancellationToken = default) =>
        SendAsync<PagedResult<BacklogRow>>(HttpMethod.Get,
            BuildUri("gts/backlog", ("page", page), ("per_page", perPage), ("tag_id", tagId), ("action", action),
                ("sort_by", sortBy), ("sort", sort.ToSortDirection())), cancellationToken: cancellationToken);

    /// <summary>
    /// Lists the most recently community-created tags.
    /// </summary>
    public Task<GetResponse<List<NewTagIndexEntry>>> GetNewTagsAsync(
        int limit = 25, CancellationToken cancellationToken = default) =>
        GetResultListAsync<NewTagIndexEntry>(BuildUri("gts/new-tags", ("limit", limit)), cancellationToken);

    #endregion

    #region Tags

    /// <summary>
    /// Looks up tags by id, at most 100 per request.
    /// </summary>
    public Task<GetResponse<List<GalleryTag>>> GetTagsByIdsAsync(
        IEnumerable<int> tagIds, CancellationToken cancellationToken = default) =>
        SendAsync<List<GalleryTag>>(HttpMethod.Get, BuildUri("tags/ids", ("ids", string.Join(',', tagIds))),
            cancellationToken: cancellationToken);

    /// <summary>
    /// Searches tags by name prefix.
    /// </summary>
    /// <param name="tagType">Tag type to search within; null searches all types.</param>
    public Task<GetResponse<List<GalleryTag>>> SearchTagsAsync(
        string query, string? tagType = null, int limit = 10, CancellationToken cancellationToken = default) =>
        SendAsync<List<GalleryTag>>(HttpMethod.Post, "tags/search",
            new TagSearchRequest { Query = query, Type = tagType, Limit = limit }, cancellationToken);

    /// <param name="tagType">tag, artist, character, parody, group, language, or category.</param>
    public Task<GetResponse<TagPage>> GetTagsAsync(
        string tagType, TagSort sort = TagSort.Popular, int page = 1, int perPage = 25,
        CancellationToken cancellationToken = default) =>
        SendAsync<TagPage>(HttpMethod.Get,
            BuildUri($"tags/{Uri.EscapeDataString(tagType)}", ("sort", sort.ToTagSort()), ("page", page),
                ("per_page", perPage)), cancellationToken: cancellationToken);

    public Task<GetResponse<GalleryTag>> GetTagAsync(
        string tagType, string slug, CancellationToken cancellationToken = default) =>
        SendAsync<GalleryTag>(HttpMethod.Get, $"tags/{Uri.EscapeDataString(tagType)}/{Uri.EscapeDataString(slug)}",
            cancellationToken: cancellationToken);

    #endregion

    #region Taxonomy

    /// <summary>
    /// Gets whether link proposals are open and which Mastodon and Misskey instances they accept.
    /// </summary>
    public Task<GetResponse<TaxonomyLinkServices>> GetTaxonomyLinkServicesAsync(
        CancellationToken cancellationToken = default) =>
        SendAsync<TaxonomyLinkServices>(HttpMethod.Get, "taxonomy/link-services",
            cancellationToken: cancellationToken);

    /// <summary>
    /// Lists pending tag suggestions.
    /// </summary>
    /// <param name="tier">all, trending, active, declined, mine, or held.</param>
    /// <param name="held">yes = held for an admin, no = not held; null for either.</param>
    public Task<GetResponse<PagedResult<TaxonomySuggestion>>> GetTaxonomySuggestionsAsync(
        string tier = "all", TaxonomySuggestionFilter? filter = null, int? targetTagId = null, string? held = null,
        CancellationToken cancellationToken = default) =>
        SendAsync<PagedResult<TaxonomySuggestion>>(HttpMethod.Get,
            BuildTaxonomyUri("taxonomy", filter, ("tier", tier), ("target_tag_id", targetTagId), ("held", held)),
            cancellationToken: cancellationToken);

    /// <summary>
    /// Gets the pending count and recently accepted tag suggestions.
    /// </summary>
    public Task<GetResponse<TaxonomyStats>> GetTaxonomyStatsAsync(CancellationToken cancellationToken = default) =>
        SendAsync<TaxonomyStats>(HttpMethod.Get, "taxonomy/stats", cancellationToken: cancellationToken);

    /// <summary>
    /// Lists resolved tag suggestions.
    /// </summary>
    /// <param name="status">all, accepted, rejected, or withdrawn. all excludes withdrawn.</param>
    public Task<GetResponse<PagedResult<TaxonomySuggestion>>> GetResolvedTaxonomySuggestionsAsync(
        string status = "all", TaxonomySuggestionFilter? filter = null,
        CancellationToken cancellationToken = default) =>
        SendAsync<PagedResult<TaxonomySuggestion>>(HttpMethod.Get,
            BuildTaxonomyUri("taxonomy/resolved", filter, ("status", status)), cancellationToken: cancellationToken);

    public Task<GetResponse<TaxonomySuggestion>> GetTaxonomySuggestionAsync(
        Guid suggestionId, CancellationToken cancellationToken = default) =>
        SendAsync<TaxonomySuggestion>(HttpMethod.Get, $"taxonomy/{suggestionId}",
            cancellationToken: cancellationToken);

    public Task<GetResponse<PagedResult<TaxonomyComment>>> GetTaxonomyCommentsAsync(
        Guid suggestionId, int page = 1, int perPage = 50, CancellationToken cancellationToken = default) =>
        SendAsync<PagedResult<TaxonomyComment>>(HttpMethod.Get,
            BuildUri($"taxonomy/{suggestionId}/comments", ("page", page), ("per_page", perPage)),
            cancellationToken: cancellationToken);

    /// <summary>
    /// Lists the galleries attached to a tag suggestion as examples, newest first.
    /// </summary>
    public Task<GetResponse<PagedResult<TaxonomyExample>>> GetTaxonomyExamplesAsync(
        Guid suggestionId, int page = 1, int perPage = 20, CancellationToken cancellationToken = default) =>
        SendAsync<PagedResult<TaxonomyExample>>(HttpMethod.Get,
            BuildUri($"taxonomy/{suggestionId}/examples", ("page", page), ("per_page", perPage)),
            cancellationToken: cancellationToken);

    public Task<GetResponse<List<TaxonomyEdit>>> GetTaxonomyEditsAsync(
        Guid suggestionId, CancellationToken cancellationToken = default) =>
        GetResultListAsync<TaxonomyEdit>($"taxonomy/{suggestionId}/edits", cancellationToken);

    #endregion

    #region Comments

    /// <summary>
    /// Gets a gallery's comments, newest first.
    /// </summary>
    public Task<GetResponse<PagedResult<Comment>>> GetGalleryCommentsAsync(
        int galleryId, int page = 1, int perPage = 50, CancellationToken cancellationToken = default) =>
        SendAsync<PagedResult<Comment>>(HttpMethod.Get,
            BuildUri($"galleries/{galleryId}/comments", ("page", page), ("per_page", perPage)),
            cancellationToken: cancellationToken);

    public Task<GetResponse<int>> GetGalleryCommentCountAsync(
        int galleryId, CancellationToken cancellationToken = default) =>
        SendAsync<int>(HttpMethod.Get, $"galleries/{galleryId}/comments/count", cancellationToken: cancellationToken);

    #endregion

    #region Search

    /// <summary>
    /// Searches galleries. Supports keywords, <c>"exact phrases"</c>, <c>-negation</c>, tag filters like
    /// <c>artist:name</c>, and numeric/date filters like <c>pages:&gt;10</c> and <c>uploaded:&lt;7d</c>.
    /// </summary>
    public Task<GetResponse<PagedResult<GalleryListItem>>> SearchGalleriesAsync(
        string query, GallerySort sort = GallerySort.Date, int page = 1,
        CancellationToken cancellationToken = default) =>
        SendAsync<PagedResult<GalleryListItem>>(HttpMethod.Get,
            BuildUri("search", ("query", query), ("sort", sort.ToGallerySort()), ("page", page)),
            cancellationToken: cancellationToken);

    #endregion

    #region User

    /// <summary>
    /// Gets the authenticated user's profile. The email is always hidden for API key auth.
    /// </summary>
    public Task<GetResponse<CurrentUser>> GetCurrentUserAsync(CancellationToken cancellationToken = default) =>
        SendAsync<CurrentUser>(HttpMethod.Get, "user", cancellationToken: cancellationToken);

    /// <param name="query">Search within favorites; null for all.</param>
    public Task<GetResponse<PagedResult<GalleryListItem>>> GetFavoritesAsync(
        string? query = null, int page = 1, CancellationToken cancellationToken = default) =>
        SendAsync<PagedResult<GalleryListItem>>(HttpMethod.Get, BuildUri("favorites", ("q", query), ("page", page)),
            cancellationToken: cancellationToken);

    public Task<GetResponse<RandomGallery>> GetRandomFavoriteAsync(CancellationToken cancellationToken = default) =>
        SendAsync<RandomGallery>(HttpMethod.Get, "favorites/random", cancellationToken: cancellationToken);

    public Task<GetResponse<Blacklist>> GetBlacklistAsync(CancellationToken cancellationToken = default) =>
        SendAsync<Blacklist>(HttpMethod.Get, "blacklist", cancellationToken: cancellationToken);

    /// <summary>
    /// Adds tags to, and removes tags from, the authenticated user's blacklist.
    /// </summary>
    public Task<GetResponse<BlacklistUpdateResult>> UpdateBlacklistAsync(
        IEnumerable<int>? addedTagIds = null, IEnumerable<int>? removedTagIds = null,
        CancellationToken cancellationToken = default) =>
        SendAsync<BlacklistUpdateResult>(HttpMethod.Post, "blacklist",
            new BlacklistUpdateRequest { Added = [..addedTagIds ?? []], Removed = [..removedTagIds ?? []] },
            cancellationToken);

    public Task<GetResponse<List<int>>> GetBlacklistIdsAsync(CancellationToken cancellationToken = default) =>
        SendAsync<List<int>>(HttpMethod.Get, "blacklist/ids", cancellationToken: cancellationToken);

    /// <summary>
    /// Gets a user's public profile. The slug must match the user's username.
    /// </summary>
    public Task<GetResponse<UserProfile>> GetUserProfileAsync(
        int userId, string slug, CancellationToken cancellationToken = default) =>
        SendAsync<UserProfile>(HttpMethod.Get, $"users/{userId}/{Uri.EscapeDataString(slug)}",
            cancellationToken: cancellationToken);

    #endregion

    private async Task<GetResponse<List<T>>> GetResultListAsync<T>(string uri, CancellationToken cancellationToken)
    {
        var response = await SendAsync<PagedResult<T>>(HttpMethod.Get, uri, cancellationToken: cancellationToken);
        return response.IsSuccess
            ? GetResponse<List<T>>.Success(response.Data!.Result)
            : new GetResponse<List<T>>
            {
                Result = response.Result,
                Message = response.Message,
                Exception = response.Exception,
                StatusCode = response.StatusCode,
                RetryAfter = response.RetryAfter
            };
    }

    private async Task<GetResponse<T>> SendAsync<T>(HttpMethod method, string uri, object? body = null,
                                                    CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(method, uri);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, body.GetType());
        }

        HttpResponseMessage response;
        try
        {
            response = await _httpClient.SendAsync(request, cancellationToken);
        }
        catch (HttpRequestException e)
        {
            return GetResponse<T>.Error($"Request to {uri} failed: {e.Message}", e);
        }

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                var retryAfter = response.Headers.RetryAfter?.Delta ??
                                 response.Headers.RetryAfter?.Date - DateTimeOffset.UtcNow;
                return GetResponse<T>.RateLimited("Rate limited by nhentai.net API.", retryAfter);
            }

            if (!response.IsSuccessStatusCode)
            {
                var error = await ReadErrorAsync(response, cancellationToken);
                return GetResponse<T>.Error($"Request to {uri} failed. Status code: {response.StatusCode}. {error}",
                    statusCode: response.StatusCode);
            }

            try
            {
                var data = await response.Content.ReadFromJsonAsync<T>(cancellationToken);
                return data is null
                    ? GetResponse<T>.Error($"Failed to deserialize response from {uri}.",
                        statusCode: response.StatusCode)
                    : GetResponse<T>.Success(data);
            }
            catch (JsonException e)
            {
                return GetResponse<T>.Error($"Failed to deserialize response from {uri}.", e, response.StatusCode);
            }
        }
    }

    private static async Task<string> ReadErrorAsync(HttpResponseMessage response,
                                                     CancellationToken cancellationToken)
    {
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        try
        {
            // Errors are {"error": "..."}, except validation errors which are FastAPI's {"detail": [...]}
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind == JsonValueKind.Object)
            {
                if (document.RootElement.TryGetProperty("error", out var error))
                {
                    return error.ToString();
                }

                if (document.RootElement.TryGetProperty("detail", out var detail))
                {
                    return detail.ToString();
                }
            }
        }
        catch (JsonException)
        {
        }

        return body;
    }

    private static string BuildTaxonomyUri(string path, TaxonomySuggestionFilter? filter,
                                           params (string Name, object? Value)[] query)
    {
        filter ??= new TaxonomySuggestionFilter();
        return BuildUri(path,
        [
            ..query,
            ("q", filter.Query),
            ("action", filter.Action),
            ("discussion", filter.Discussion),
            ("edited", filter.Edited),
            ("review", filter.Review),
            ("tag_type", filter.TagType),
            ("examples", filter.Examples),
            ("sort_by", filter.SortBy),
            ("sort", filter.Sort?.ToSortDirection()),
            ("page", filter.Page),
            ("per_page", filter.PerPage)
        ]);
    }

    /// <summary>
    /// Appends the query parameters that have a value.
    /// </summary>
    private static string BuildUri(string path, params (string Name, object? Value)[] query)
    {
        var builder = new StringBuilder(path);
        var separator = '?';
        foreach (var (name, value) in query)
        {
            if (value is null)
            {
                continue;
            }

            var formatted = Convert.ToString(value, CultureInfo.InvariantCulture)!;
            builder.Append(separator).Append(name).Append('=').Append(Uri.EscapeDataString(formatted));
            separator = '&';
        }

        return builder.ToString();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _httpClient.Dispose();
        GC.SuppressFinalize(this);
    }

    ~NHentaiClient()
    {
        Dispose();
    }
}
