namespace NicheImageRipper.Service;

/// <summary>Protocol values the Service and its clients must agree on.</summary>
public static class ApiConstants
{
    /// <summary>Request header that carries the API key.</summary>
    public const string ApiKeyHeader = "X-API-Key";

    /// <summary>Name of the authentication scheme that checks <see cref="ApiKeyHeader"/>.</summary>
    public const string ApiKeyScheme = "ApiKey";

    /// <summary>Path of the WebSocket endpoint that streams events to clients.</summary>
    public const string EventsPath = "/ws/events";
}
