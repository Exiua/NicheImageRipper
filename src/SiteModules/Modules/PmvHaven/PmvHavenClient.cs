using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using NicheImageRipper.Sdk.Exceptions;
using NicheImageRipper.Sdk.SiteParsing;
using NicheImageRipper.SiteModules.Modules.PmvHaven.Models;

namespace NicheImageRipper.SiteModules.Modules.PmvHaven;

public sealed class PmvHavenClient : IDisposable
{
    private const string ApiBase = "https://pmvhaven.com/api";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _httpClient;
    private readonly bool _ownsClient;

    public PmvHavenClient() : this(RateLimitingHandler.CreateClient(), true)
    {
    }

    public PmvHavenClient(HttpClient httpClient) : this(httpClient, false)
    {
    }

    private PmvHavenClient(HttpClient httpClient, bool ownsClient)
    {
        _httpClient = httpClient;
        _ownsClient = ownsClient;
    }

    /// <summary>
    ///     Gets the full details of a video
    /// </summary>
    /// <param name="id">The video id (the <c>_id</c> field)</param>
    /// <param name="cancellationToken">A token to cancel the operation</param>
    public async Task<PmvHavenVideoDetails> GetVideoInfo(string id, CancellationToken cancellationToken = default)
    {
        var url = $"{ApiBase}/videos/{Uri.EscapeDataString(id)}";
        var response = await GetAsync<PmvHavenVideoResponse>(url, $"video {id}", cancellationToken);
        return response.Data ?? throw new RipperException($"PmvHaven returned no data for video {id}.");
    }

    /// <summary>
    ///     Gets a user's profile
    /// </summary>
    /// <param name="userId">The user id (same as a video's <c>uploaderId</c> or a playlist's <c>ownerId</c>)</param>
    /// <param name="cancellationToken">A token to cancel the operation</param>
    public async Task<PmvHavenUser> GetUser(string userId, CancellationToken cancellationToken = default)
    {
        var url = $"{ApiBase}/users/{Uri.EscapeDataString(userId)}";
        var response = await GetAsync<PmvHavenUserResponse>(url, $"user {userId}", cancellationToken);
        return response.Data ?? throw new RipperException($"PmvHaven returned no data for user {userId}.");
    }

    /// <summary>
    ///     Gets a single page of videos uploaded by a user
    /// </summary>
    /// <param name="userId">The user id or username</param>
    /// <param name="page">1-based page number</param>
    /// <param name="cancellationToken">A token to cancel the operation</param>
    public Task<PmvHavenVideoListResponse> GetUserVideos(string userId, int page = 1,
                                                         CancellationToken cancellationToken = default)
    {
        var url = $"{ApiBase}/videos?uploader={Uri.EscapeDataString(userId)}&page={page}";
        return GetAsync<PmvHavenVideoListResponse>(url, $"videos of user {userId}", cancellationToken);
    }

    /// <summary>
    ///     Enumerates every video uploaded by a user, across all pages
    /// </summary>
    /// <param name="userId">The user id or username</param>
    /// <param name="cancellationToken">A token to cancel the operation</param>
    public async IAsyncEnumerable<PmvHavenVideo> GetAllUserVideos(string userId,
                                                                  [EnumeratorCancellation]
                                                                  CancellationToken cancellationToken = default)
    {
        for (var page = 1;; page++)
        {
            var response = await GetUserVideos(userId, page, cancellationToken);
            var videos = response.Videos.Count > 0 ? response.Videos : response.Data;
            foreach (var video in videos)
            {
                yield return video;
            }

            if (videos.Count == 0 || response.Pagination is not { HasNextPage: true })
            {
                yield break;
            }
        }
    }

    /// <summary>
    ///     Gets a playlist along with a single page of its video details
    /// </summary>
    /// <param name="playlistId">The playlist id (the <c>_id</c> field)</param>
    /// <param name="page">1-based page number</param>
    /// <param name="cancellationToken">A token to cancel the operation</param>
    public Task<PmvHavenPlaylistResponse> GetPlaylist(string playlistId, int page = 1,
                                                      CancellationToken cancellationToken = default)
    {
        var url = $"{ApiBase}/playlists/{Uri.EscapeDataString(playlistId)}?page={page}";
        return GetAsync<PmvHavenPlaylistResponse>(url, $"playlist {playlistId}", cancellationToken);
    }

    /// <summary>
    ///     Enumerates the details of every video in a playlist, across all pages
    /// </summary>
    /// <param name="playlistId">The playlist id (the <c>_id</c> field)</param>
    /// <param name="cancellationToken">A token to cancel the operation</param>
    public async IAsyncEnumerable<PmvHavenPlaylistVideo> GetPlaylistVideos(string playlistId,
                                                                           [EnumeratorCancellation]
                                                                           CancellationToken cancellationToken =
                                                                               default)
    {
        for (var page = 1;; page++)
        {
            var response = await GetPlaylist(playlistId, page, cancellationToken);
            var videos = response.Data?.VideoDetails ?? [];
            foreach (var video in videos)
            {
                yield return video;
            }

            if (videos.Count == 0 || response.Pagination is not { HasNextPage: true })
            {
                yield break;
            }
        }
    }

    private async Task<T> GetAsync<T>(string url, string description, CancellationToken cancellationToken)
        where T : PmvHavenResponse
    {
        using var response = await _httpClient.GetAsync(url, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new RipperException(
                $"Failed to get {description} from PmvHaven. Status code: {response.StatusCode}");
        }

        T? result;
        try
        {
            result = await response.Content.ReadFromJsonAsync<T>(JsonOptions, cancellationToken);
        }
        catch (JsonException e)
        {
            throw new RipperException($"Failed to parse PmvHaven response for {description}.", e);
        }

        if (result is not { Success: true })
        {
            throw new RipperException($"PmvHaven reported failure for {description}.");
        }

        return result;
    }

    public void Dispose()
    {
        if (_ownsClient)
        {
            _httpClient.Dispose();
        }
    }
}