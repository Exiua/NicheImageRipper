using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Reactive;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NicheImageRipper.Core.DataStructures;
using NicheImageRipper.Core.Utility;
using NicheImageRipper.Gui.Models;
using NicheImageRipper.Gui.Models.Thin;
using NicheImageRipper.Sdk.Configuration;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Utility;
using NicheImageRipper.Service;
using NicheImageRipper.Service.Models.Requests;
using NicheImageRipper.Service.Models.Responses;
using NicheImageRipper.Service.Models.WebSocket;

using Config = NicheImageRipper.Service.Models.Configs.Config;

namespace NicheImageRipper.Gui.Services.Thin;
public class BackendConnector(HttpClient httpClient) : IBackendConnector, IDisposable
{
    /// <summary>Chunk size for WebSocket reads; larger messages are assembled from several chunks.</summary>
    private const int WebSocketReceiveBufferSize = 8192;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };
    // The same instance the rest of the thin GUI saves, so an API key or endpoint set here isn't lost on save
    private static GuiThinConfig Config => GuiThinConfig.Instance;

    private ClientWebSocket _webSocket = new();
    private readonly SemaphoreSlim _webSocketSendLock = new(1, 1);
    private bool _disposed;
    public string ApiKey { get => Config.ApiKey; set => Config.ApiKey = value; }
    public string EndpointUri { get => Config.EndpointUri; set => Config.EndpointUri = value; }
    public WsLogLevel LogLevel { get; private set; } = WsLogLevel.Information;

    public event Action<LogEntryModel>? LogReceived;
    public event Action? QueueUpdated;
    public event Action<int, int>? ProgressChanged;
    public event Action<string, int, int>? RipProgressChanged;
    public event Action? HistoryUpdated;
    public event Action<string>? UnknownEventReceived;

    private void EnsureConfigured()
    {
        if (string.IsNullOrWhiteSpace(EndpointUri))
        {
            throw new InvalidOperationException("Endpoint URI is not configured.");
        }

        if (string.IsNullOrWhiteSpace(ApiKey))
        {
            throw new InvalidOperationException("API Key is not configured.");
        }
    }

    private HttpRequestMessage CreateRequest(HttpMethod method, string path)
    {
        EnsureConfigured();
        var baseUri = new Uri(EndpointUri);
        var uri = new Uri(baseUri, path);
        var request = new HttpRequestMessage(method, uri);
        request.Headers.Remove(ApiConstants.ApiKeyHeader);
        request.Headers.Add(ApiConstants.ApiKeyHeader, ApiKey);
        return request;
    }

    private HttpRequestMessage CreateRequest<T>(HttpMethod method, string path, T payload)
    {
        var request = CreateRequest(method, path);
        var serializedPayload = JsonSerializer.Serialize(payload, JsonOptions);
        var content = new StringContent(serializedPayload, Encoding.UTF8, "application/json");
        request.Content = content;
        return request;
    }

    private async Task<T> SendAsync<T>(HttpMethod method, string path, CancellationToken cancellationToken = default)
    {
        using var request = CreateRequest(method, path);
        using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<T>(JsonOptions, cancellationToken) ?? throw new InvalidOperationException($"Server returned no {typeof(T).Name} value.");
    }

    private async Task<TResponse> SendAsync<TRequest, TResponse>(HttpMethod method, string path, TRequest payload, CancellationToken cancellationToken = default)
    {
        using var request = CreateRequest(method, path, payload);
        using var response = await httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        if (typeof(TResponse) == typeof(Unit))
        {
            return (TResponse)(object)new Unit();
        }

        return await response.Content.ReadFromJsonAsync<TResponse>(JsonOptions, cancellationToken) ?? throw new InvalidOperationException($"Server returned no {typeof(TResponse).Name} value.");
    }

    public async Task<string[]> GetQueueSnapshotAsync(CancellationToken cancellationToken = default)
    {
        return await SendAsync<string[]>(HttpMethod.Get, "api/queue", cancellationToken);
    }

    public async Task<RejectedUrlsInfo> QueueUrlsAsync(string urls, bool force = false, CancellationToken cancellationToken = default)
    {
        var request = new QueueRequest
        {
            Urls = urls,
        };
        return await SendAsync<QueueRequest, RejectedUrlsInfo>(HttpMethod.Post, $"api/queue?force={force}", request, cancellationToken: cancellationToken);
    }

    public Task<int> GetQueueCountAsync(CancellationToken cancellationToken = default)
    {
        return SendAsync<int>(HttpMethod.Get, "api/queue/count", cancellationToken);
    }

    public async Task<string?> SaveQueueToFileAndClearAsync(CancellationToken cancellationToken = default)
    {
        var response = await SendAsync<SavedQueueResponse>(HttpMethod.Post, "api/queue/save-and-clear", cancellationToken);
        return response.Path;
    }

    public Task<List<string>> QueueUrlsFromEmptyDirectoriesAsync(CancellationToken cancellationToken = default)
    {
        return SendAsync<List<string>>(HttpMethod.Post, "api/queue/from-empty-folders", cancellationToken);
    }

    public async Task<string?> GetCurrentUrlAsync(CancellationToken cancellationToken = default)
    {
        var response = await SendAsync<CurrentUrlResponse>(HttpMethod.Get, "api/queue/current", cancellationToken);
        return response.Url;
    }

    public Task<ActiveRipsResponse> GetActiveRipsAsync(CancellationToken cancellationToken = default)
    {
        return SendAsync<ActiveRipsResponse>(HttpMethod.Get, "api/queue/active", cancellationToken);
    }

    public Task<CurrentRipFiles> GetCurrentRipFilesAsync(string? url = null, CancellationToken cancellationToken = default)
    {
        return SendAsync<CurrentRipFiles>(HttpMethod.Get, WithUrl("api/queue/current/files", url), cancellationToken);
    }

    /// <summary><paramref name="path"/> with a <c>url</c> query parameter picking a rip, if one is given.</summary>
    private static string WithUrl(string path, string? url) =>
        url is null ? path : $"{path}?url={Uri.EscapeDataString(url)}";

    public async Task DequeueUrlsAsync(string[] urls, CancellationToken cancellationToken = default)
    {
        if (urls.Length == 0)
        {
            return;
        }

        await SendAsync<string[], Unit>(HttpMethod.Delete, "api/queue", urls, cancellationToken: cancellationToken);
    // using var request = CreateRequest(HttpMethod.Delete, "api/queue", urls);
    // using var response = await httpClient.SendAsync(request, cancellationToken);
    //
    // response.EnsureSuccessStatusCode();
    }

    public Task LoadUrlsAsync(IEnumerable<string> urls, CancellationToken cancellationToken = default)
    {
        var urlList = urls as string[] ?? urls.ToArray();
        return SendAsync<string[], Unit>(HttpMethod.Post, "api/queue/load", urlList, cancellationToken: cancellationToken);
    }

    public Task<bool> RipAsync(CancellationToken cancellationToken = default)
    {
        return SendAsync<bool>(HttpMethod.Post, "api/state/rip", cancellationToken);
    }

    public Task<bool> PauseAsync(CancellationToken cancellationToken = default)
    {
        return SendAsync<bool>(HttpMethod.Post, "api/state/pause", cancellationToken);
    }

    public Task<bool> ResumeAsync(CancellationToken cancellationToken = default)
    {
        return SendAsync<bool>(HttpMethod.Post, "api/state/resume", cancellationToken);
    }

    public Task<bool> SkipCurrentFileAsync(string? url = null, CancellationToken cancellationToken = default)
    {
        return SendAsync<bool>(HttpMethod.Post, WithUrl("api/state/skip-file", url), cancellationToken);
    }

    public Task<bool> RestartRipAsync(string url, bool cleanStart = false, CancellationToken cancellationToken = default)
    {
        var path = WithUrl("api/state/restart", url);
        return SendAsync<bool>(HttpMethod.Post, cleanStart ? $"{path}&cleanStart=true" : path, cancellationToken);
    }

    public Task<bool> GetPausedStateAsync(CancellationToken cancellationToken = default)
    {
        return SendAsync<bool>(HttpMethod.Get, "api/state/paused", cancellationToken);
    }

    public Task<bool> GetIsRippingStateAsync(CancellationToken cancellationToken = default)
    {
        return SendAsync<bool>(HttpMethod.Get, "api/state/is-ripping", cancellationToken);
    }

    public Task<IEnumerable<HistoryEntry>> GetHistoryAsync(GetHistoryRequest request, CancellationToken cancellationToken = default)
    {
        return SendAsync<IEnumerable<HistoryEntry>>(HttpMethod.Get, "api/history" + request.ToQuery(), cancellationToken);
    }

    public Task<int> GetHistoryCountAsync(CancellationToken cancellationToken = default)
    {
        return SendAsync<int>(HttpMethod.Get, "api/history/count", cancellationToken);
    }

    public async Task<GeneralConfig> GetConfigAsync(CancellationToken cancellationToken = default)
    {
        var config = await SendAsync<GeneralConfig>(HttpMethod.Get, "api/settings", cancellationToken);
        return config;
    }

    public async Task UpdateConfigAsync(Config config, CancellationToken cancellationToken = default)
    {
        await SendAsync<Config, Unit>(HttpMethod.Patch, "api/settings", config, cancellationToken: cancellationToken);
    }

    public Task<string[]> GetSiteNamesAsync(CancellationToken cancellationToken = default)
    {
        return SendAsync<string[]>(HttpMethod.Get, "api/settings/sites", cancellationToken);
    }

    public Task<Dictionary<string, GalleryUpdateSupport>> GetGalleryUpdateSupportAsync(
        CancellationToken cancellationToken = default)
    {
        return SendAsync<Dictionary<string, GalleryUpdateSupport>>(HttpMethod.Get, "api/settings/sites/update-support",
            cancellationToken);
    }

    public Task<Dictionary<string, SiteSettingsSchema>> GetSiteSettingsSchemasAsync(
        CancellationToken cancellationToken = default)
    {
        return SendAsync<Dictionary<string, SiteSettingsSchema>>(HttpMethod.Get, "api/settings/sites/settings-schema",
            cancellationToken);
    }

    public async Task<Version> GetCurrentVersionAsync(CancellationToken cancellationToken = default)
    {
        var versionString = await SendAsync<string>(HttpMethod.Get, "api/version", cancellationToken);
        return Version.TryParse(versionString, out var version) ? version : throw new InvalidOperationException($"Server returned invalid version string: {versionString}");
    }

    public Task<UpdateCheckResponse> CheckForUpdateAsync(CancellationToken cancellationToken = default)
    {
        return SendAsync<UpdateCheckResponse>(HttpMethod.Get, "api/version/latest", cancellationToken);
    }

    public Task ClearCacheAsync(CancellationToken cancellationToken = default)
    {
        return SendAsync<Unit>(HttpMethod.Post, "api/state/clear-cache", cancellationToken);
    }

    public Task SaveStateAsync(CancellationToken cancellationToken = default)
    {
        return SendAsync<Unit>(HttpMethod.Post, "api/state/save", cancellationToken);
    }

    public async Task ConnectWebSocketAsync(CancellationToken cancellationToken = default)
    {
        EnsureConfigured();
        _webSocket.Dispose();
        var socket = new ClientWebSocket();
        socket.Options.SetRequestHeader(ApiConstants.ApiKeyHeader, ApiKey);
        var baseUri = new Uri(EndpointUri.TrimEnd('/'));
        var wsUri = new UriBuilder(baseUri)
        {
            Scheme = baseUri.Scheme == Uri.UriSchemeHttps ? "wss" : "ws",
            Path = ApiConstants.EventsPath,
            Query = $"logLevel={LogLevel}",
        }.Uri;
        await socket.ConnectAsync(wsUri, cancellationToken);
        _webSocket = socket;
        //_connected = true;
        _ = Task.Run(() => ReceiveLoopAsync(socket, cancellationToken), cancellationToken);
    }

    public async Task SetLogLevelAsync(WsLogLevel level, CancellationToken cancellationToken = default)
    {
        LogLevel = level;
        var socket = _webSocket;
        if (socket.State != WebSocketState.Open)
        {
            return;
        }

        var message = JsonSerializer.SerializeToUtf8Bytes(new WsClientMessage
        {
            Type = WsClientMessageType.SetLogLevel,
            LogLevel = level,
        });

        // A WebSocket allows only one send at a time
        await _webSocketSendLock.WaitAsync(cancellationToken);
        try
        {
            await socket.SendAsync(message, WebSocketMessageType.Text, endOfMessage: true, cancellationToken);
        }
        finally
        {
            _webSocketSendLock.Release();
        }
    }

    public async Task DisconnectWebSocketAsync(CancellationToken cancellationToken = default)
    {
        if (_webSocket.State is WebSocketState.Open or WebSocketState.CloseReceived)
        {
            await _webSocket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Client disconnect", cancellationToken);
        }

        //_connected = false;
        _webSocket.Dispose();
    }

    private async Task ReceiveLoopAsync(ClientWebSocket socket, CancellationToken cancellationToken)
    {
        var buffer = new byte[WebSocketReceiveBufferSize];
        var segment = new ArraySegment<byte>(buffer);
        while (!cancellationToken.IsCancellationRequested && socket.State == WebSocketState.Open)
        {
            using var ms = new MemoryStream();
            WebSocketReceiveResult result;
            do
            {
                result = await socket.ReceiveAsync(segment, cancellationToken);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Closing", cancellationToken);
                    return;
                }

                if (result.MessageType != WebSocketMessageType.Text)
                {
                    continue;
                }

                ms.Write(buffer, 0, result.Count);
            }
            while (!result.EndOfMessage);
            var json = Encoding.UTF8.GetString(ms.ToArray());
            try
            {
                var envelope = JsonSerializer.Deserialize<WsEnvelope>(json);
                if (envelope is null)
                {
                    continue;
                }

                switch (envelope.EventType)
                {
                    case WsEventType.Log:
                    {
                        var logEvent = envelope.Payload.Deserialize<LogEntryModel>(options: JsonOptions);
                        if (logEvent is not null)
                        {
                            LogReceived?.Invoke(logEvent);
                        }

                        break;
                    }

                    case WsEventType.QueueUpdate:
                    {
                        QueueUpdated?.Invoke();
                        break;
                    }

                    case WsEventType.HistoryUpdate:
                    {
                        HistoryUpdated?.Invoke();
                        break;
                    }

                    case WsEventType.ProgressChange:
                    {
                        var progressEvent = envelope.Payload.Deserialize<ProgressChangedEvent>();
                        if (progressEvent is not null)
                        {
                            ProgressChanged?.Invoke(progressEvent.Current, progressEvent.Total);
                        }

                        break;
                    }

                    case WsEventType.RipProgressChange:
                    {
                        var ripProgressEvent = envelope.Payload.Deserialize<RipProgressChangedEvent>();
                        if (ripProgressEvent is not null)
                        {
                            RipProgressChanged?.Invoke(ripProgressEvent.Url, ripProgressEvent.Current,
                                ripProgressEvent.Total);
                        }

                        break;
                    }

                    case WsEventType.LogLevelChanged:
                    {
                        break;
                    }

                    case WsEventType.Unknown:
                    default:
                    {
                        UnknownEventReceived?.Invoke(json);
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                LogReceived?.Invoke(new LogEntryModel { Timestamp = DateTimeOffset.UtcNow, Level = "Error", Message = "Malformed WebSocket payload received", Exception = $"Raw: {json}\n\nError: {ex}" });
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _webSocket.Dispose();
        _webSocketSendLock.Dispose();
        GC.SuppressFinalize(this);
    }
}