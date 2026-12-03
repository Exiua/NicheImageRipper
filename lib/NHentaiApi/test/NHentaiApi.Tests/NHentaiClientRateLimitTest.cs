using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using NHentaiApi.Models;
using NHentaiApi.RateLimiting;

namespace NHentaiApi.Tests;

/// <summary>
/// Endpoint budgets are process-wide, so tests that send through the client can't run in parallel.
/// </summary>
[CollectionDefinition(nameof(ClientRateLimitCollection), DisableParallelization = true)]
public class ClientRateLimitCollection;

[Collection(nameof(ClientRateLimitCollection))]
public class NHentaiClientRateLimitTest
{
    private const string GalleryJson = """{"id":1,"media_id":"10","title":{"english":"Test","pretty":"Test"}}""";

    public NHentaiClientRateLimitTest()
    {
        EndpointLimits.ResetAll(); // fresh budgets per test
    }

    [Fact]
    public async Task RetriesAfterRetryAfterOn429()
    {
        var handler = new StubHandler(TooManyRequests(TimeSpan.FromSeconds(1)), Ok(GalleryJson));
        using var client = new NHentaiClient(handler, null, NHentaiClient.DefaultUserAgent, 3);
        var stopwatch = Stopwatch.StartNew();

        var response = await client.GetGalleryAsync(1, cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(response.IsSuccess, response.Message);
        Assert.Equal(1, response.Data!.Id);
        Assert.Equal(2, handler.Requests);
        Assert.True(stopwatch.Elapsed >= TimeSpan.FromSeconds(1) - TimeSpan.FromMilliseconds(30),
            $"Elapsed {stopwatch.Elapsed}");
    }

    [Fact]
    public async Task MaxBackoffCapsRetryAfter()
    {
        var handler = new StubHandler(TooManyRequests(TimeSpan.FromSeconds(60)), Ok(GalleryJson));
        using var client = new NHentaiClient(handler, null, NHentaiClient.DefaultUserAgent, 3,
            TimeSpan.FromSeconds(1));
        var stopwatch = Stopwatch.StartNew();

        var response = await client.GetGalleryAsync(1, cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(response.IsSuccess, response.Message);
        Assert.Equal(2, handler.Requests);
        Assert.True(stopwatch.Elapsed >= TimeSpan.FromSeconds(1) - TimeSpan.FromMilliseconds(30),
            $"Elapsed {stopwatch.Elapsed}");
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(10), $"Elapsed {stopwatch.Elapsed}");
    }

    [Fact]
    public async Task ZeroMaxBackoffRetriesWithoutWaiting()
    {
        var handler = new StubHandler(TooManyRequests(TimeSpan.FromSeconds(60)), Ok(GalleryJson));
        using var client = new NHentaiClient(handler, null, NHentaiClient.DefaultUserAgent, 3, TimeSpan.Zero);
        var stopwatch = Stopwatch.StartNew();

        var response = await client.GetGalleryAsync(1, cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(response.IsSuccess, response.Message);
        Assert.Equal(2, handler.Requests);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(10), $"Elapsed {stopwatch.Elapsed}");
    }

    [Fact]
    public async Task ReturnsRateLimitedOnceRetriesAreExhausted()
    {
        var handler = new StubHandler(TooManyRequests(TimeSpan.FromSeconds(60)));
        using var client = new NHentaiClient(handler, null, NHentaiClient.DefaultUserAgent, 0);

        var response = await client.GetGalleryAsync(1, cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(response.IsRateLimited);
        Assert.Equal(TimeSpan.FromSeconds(60), response.RetryAfter);
        Assert.Equal(1, handler.Requests);
    }

    [Fact]
    public async Task A429PausesTheEndpointForOtherCallers()
    {
        var handler = new StubHandler(TooManyRequests(TimeSpan.FromSeconds(1)));
        using var client = new NHentaiClient(handler, null, NHentaiClient.DefaultUserAgent, 0);
        await client.GetGalleryAsync(1, cancellationToken: TestContext.Current.CancellationToken);
        var stopwatch = Stopwatch.StartNew();

        // The client gave up straight away, but the pause still applies to the next request to the endpoint
        handler.Enqueue(Ok(GalleryJson));
        var response = await client.GetGalleryAsync(1, cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(response.IsSuccess, response.Message);
        Assert.True(stopwatch.Elapsed >= TimeSpan.FromSeconds(1) - TimeSpan.FromMilliseconds(30),
            $"Elapsed {stopwatch.Elapsed}");
    }

    [Fact]
    public async Task OtherEndpointsAreNotPaused()
    {
        var handler = new StubHandler(TooManyRequests(TimeSpan.FromSeconds(60)));
        using var client = new NHentaiClient(handler, null, NHentaiClient.DefaultUserAgent, 0);
        await client.GetGalleryAsync(1, cancellationToken: TestContext.Current.CancellationToken);
        var stopwatch = Stopwatch.StartNew();

        handler.Enqueue(Ok("""{"image_servers":["https://i1.nhentai.net"],"thumb_servers":[]}"""));
        var response = await client.GetCdnConfigAsync(TestContext.Current.CancellationToken);

        Assert.True(response.IsSuccess, response.Message);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(5), $"Elapsed {stopwatch.Elapsed}");
    }

    [Fact]
    public void AuthenticatedCallersGetTheirOwnTier()
    {
        Assert.Equal([RateLimit.PerMinute(20)], EndpointLimits.Gallery.For(authenticated: false));
        Assert.Equal([RateLimit.PerMinute(45)], EndpointLimits.Gallery.For(authenticated: true));
        Assert.NotSame(EndpointLimits.Gallery.GetLimiter(false), EndpointLimits.Gallery.GetLimiter(true));
        Assert.Same(EndpointLimits.Gallery.GetLimiter(true), EndpointLimits.Gallery.GetLimiter(true));
    }

    private static HttpResponseMessage Ok(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static HttpResponseMessage TooManyRequests(TimeSpan retryAfter) =>
        new(HttpStatusCode.TooManyRequests)
        {
            Content = new StringContent("""{"error":"Rate limit exceeded"}""", Encoding.UTF8, "application/json"),
            Headers = { RetryAfter = new RetryConditionHeaderValue(retryAfter) }
        };

    /// <summary>
    /// Answers with the queued responses in order, repeating the last one.
    /// </summary>
    private sealed class StubHandler(params HttpResponseMessage[] responses) : HttpMessageHandler
    {
        private readonly Queue<HttpResponseMessage> _responses = new(responses);
        private HttpResponseMessage? _last;

        public int Requests { get; private set; }

        public void Enqueue(HttpResponseMessage response) => _responses.Enqueue(response);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                                                               CancellationToken cancellationToken)
        {
            Requests++;
            if (_responses.TryDequeue(out var response))
            {
                _last = response;
                return Task.FromResult(response);
            }

            return Task.FromResult(Clone(_last!));
        }

        private static HttpResponseMessage Clone(HttpResponseMessage response)
        {
            var clone = new HttpResponseMessage(response.StatusCode) { Content = response.Content };
            clone.Headers.RetryAfter = response.Headers.RetryAfter;
            return clone;
        }
    }
}
