using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FlareSolverrIntegration;
using NicheImageRipper.Sdk.Managers;

namespace NicheImageRipper.Sdk.Tests;

/// <summary>The shared session against a fake FlareSolverr that the test controls.</summary>
public sealed class FlareSolverrManagerTest
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly FakeFlareSolverr _server = new();
    private readonly FlareSolverrManager _manager;

    public FlareSolverrManagerTest()
    {
        _manager = new FlareSolverrManager(
            new FlareSolverrClient("http://flaresolverr.test/v1", new HttpClient(_server)));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ConcurrentFirstRequestsShareOneNewSession()
    {
        _server.HoldRequests = false;

        await Task.WhenAll(Enumerable.Range(0, 8)
                                     .Select(i => _manager.GetSiteSolution($"https://a.test/{i}", cancellationToken: Ct)))
                  .WaitAsync(Timeout, Ct);

        Assert.Equal(1, _server.Count("sessions.create"));
        Assert.Single(_server.SessionsUsed.Distinct());
    }

    [Fact]
    public async Task DeletingAnIdleSessionDestroysItStraightAway()
    {
        _server.HoldRequests = false;
        await _manager.GetSiteSolution("https://a.test/1", cancellationToken: Ct);

        await _manager.DeleteSession(cancellationToken: Ct);

        Assert.Equal(["session-1"], _server.Destroyed);
    }

    [Fact]
    public async Task DeletingASessionInUseWaitsForTheRequest()
    {
        var request = _manager.GetSiteSolution("https://a.test/1", cancellationToken: Ct);
        await _server.RequestArrived.Task.WaitAsync(Timeout, Ct);

        await _manager.DeleteSession(cancellationToken: Ct);
        Assert.Empty(_server.Destroyed);

        _server.ReleaseRequests();
        await request.WaitAsync(Timeout, Ct);
        await WaitForAsync(() => _server.Destroyed.Count == 1);
        Assert.Equal(["session-1"], _server.Destroyed);
    }

    [Fact]
    public async Task RetiringSessionIsNotAdoptedByTheNextRequest()
    {
        var first = _manager.GetSiteSolution("https://a.test/1", cancellationToken: Ct);
        await _server.RequestArrived.Task.WaitAsync(Timeout, Ct);
        await _manager.DeleteSession(cancellationToken: Ct);

        // FlareSolverr still lists the retiring session, since it's deleted once the first request finishes
        _server.HoldRequests = false;
        await _manager.GetSiteSolution("https://b.test/1", cancellationToken: Ct).WaitAsync(Timeout, Ct);

        Assert.Equal("session-2", _server.SessionsUsed.Last());

        _server.ReleaseRequests();
        await first.WaitAsync(Timeout, Ct);
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + Timeout;
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("Condition not met in time");
            }

            await Task.Delay(5, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>Answers FlareSolverr's commands, holding <c>request.get</c> until released when asked to.</summary>
    private sealed class FakeFlareSolverr : HttpMessageHandler
    {
        private readonly ConcurrentQueue<string> _commands = new();
        private readonly List<string> _sessions = [];
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _created;

        public volatile bool HoldRequests = true;
        public TaskCompletionSource RequestArrived { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public ConcurrentQueue<string> SessionsUsed { get; } = new();
        public List<string> Destroyed { get; } = [];

        public int Count(string command) => _commands.Count(c => c == command);
        public void ReleaseRequests() => _release.TrySetResult();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                                                                     CancellationToken cancellationToken)
        {
            var body = JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!;
            var command = body["cmd"]!.GetValue<string>();
            _commands.Enqueue(command);
            switch (command)
            {
                case "sessions.list":
                    lock (_sessions)
                    {
                        return Ok(new { status = "ok", message = "", sessions = _sessions.ToList() });
                    }
                case "sessions.create":
                    var id = $"session-{Interlocked.Increment(ref _created)}";
                    lock (_sessions)
                    {
                        _sessions.Add(id);
                    }

                    return Ok(new { status = "ok", message = "", session = id });
                case "sessions.destroy":
                    var destroyed = body["session"]!.GetValue<string>();
                    lock (_sessions)
                    {
                        _sessions.Remove(destroyed);
                        Destroyed.Add(destroyed);
                    }

                    return Ok(new { status = "ok", message = "" });
                case "request.get":
                    SessionsUsed.Enqueue(body["session"]!.GetValue<string>());
                    RequestArrived.TrySetResult();
                    if (HoldRequests)
                    {
                        await _release.Task.WaitAsync(cancellationToken);
                    }

                    return Ok(new
                    {
                        status = "ok",
                        message = "",
                        solution = new
                        {
                            url = body["url"]!.GetValue<string>(), status = 200,
                            headers = new Dictionary<string, string>(), response = "", cookies = Array.Empty<object>(),
                            userAgent = "test",
                        },
                    });
                default:
                    throw new InvalidOperationException($"Unexpected command {command}");
            }
        }

        private static HttpResponseMessage Ok(object body) => new(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"),
        };
    }
}
