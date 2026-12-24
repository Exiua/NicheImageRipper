using System.Net;

namespace NicheImageRipper.Sdk.SiteParsing;

/// <summary>
///     Waits on <see cref="DomainRateLimiter"/> before sending each request. Sits outside the inner handler's redirect
///     handling, so only the first hop of a redirect chain counts against a budget. 429 and success responses are
///     reported back so the domain's budget backs off and recovers.
/// </summary>
public sealed class RateLimitingHandler : DelegatingHandler
{
    public RateLimitingHandler() : base(new HttpClientHandler())
    {
    }

    public RateLimitingHandler(HttpMessageHandler innerHandler) : base(innerHandler)
    {
    }

    /// <summary>An <see cref="HttpClient"/> whose requests are rate limited, optionally wrapping a configured handler.</summary>
    public static HttpClient CreateClient(HttpMessageHandler? innerHandler = null, Dictionary<string, string>? defaultHeaders = null)
    {
        var client = new HttpClient(innerHandler is null ? new RateLimitingHandler() : new RateLimitingHandler(innerHandler));
        if (defaultHeaders is null)
        {
            return client;
        }

        foreach (var (key, value) in defaultHeaders)
        {
            client.DefaultRequestHeaders.TryAddWithoutValidation(key, value);
        }

        return client;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                                                                 CancellationToken cancellationToken)
    {
        if (request.RequestUri is { IsAbsoluteUri: true } uri)
        {
            await DomainRateLimiter.WaitAsync(uri, cancellationToken);
        }

        var response = await base.SendAsync(request, cancellationToken);

        // Attribute the outcome to the last hop, which may be on another domain after redirects
        if ((response.RequestMessage?.RequestUri ?? request.RequestUri) is { IsAbsoluteUri: true } finalUri)
        {
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                DomainRateLimiter.ReportThrottled(finalUri, GetRetryAfter(response));
            }
            else if (response.IsSuccessStatusCode)
            {
                DomainRateLimiter.ReportSuccess(finalUri);
            }
        }

        return response;
    }

    private static TimeSpan? GetRetryAfter(HttpResponseMessage response) =>
        response.Headers.RetryAfter switch
        {
            { Delta: { } delta } => delta,
            { Date: { } date } => date - DateTimeOffset.UtcNow,
            _ => null,
        };
}
