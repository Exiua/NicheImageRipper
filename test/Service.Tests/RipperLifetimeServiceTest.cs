using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using NicheImageRipper.Service.Configuration;
using NicheImageRipper.Service.Models.WebSocket;
using NicheImageRipper.Service.Services;
using NicheImageRipper.Service.Singletons;
using Serilog.Events;

namespace NicheImageRipper.Service.Tests;

public sealed class RipperLifetimeServiceTest : IAsyncDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly EventRipper _ripper = new();
    private readonly FakeWebSocket _socket = new();
    private readonly WebSocketBroadcaster _broadcaster = new(NullLoggerFactory.Instance, new ServiceLoggingOptions
    {
        WebSocketMinimumLevel = LogEventLevel.Debug,
        WebSocketDefaultLevel = LogEventLevel.Information,
    });

    private readonly RipperLifetimeService _service;
    private readonly Task _connection;

    public RipperLifetimeServiceTest()
    {
        _service = new RipperLifetimeService(_ripper, _broadcaster, NullLogger<RipperLifetimeService>.Instance);
        _connection = _broadcaster.AddClientAndWaitAsync(_socket, null, TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        _socket.ClientCloses();
        await _connection.WaitAsync(Timeout);
    }

    [Fact]
    public async Task EachRipsProgressIsSentAlongsideTheTotal()
    {
        await _service.StartAsync(TestContext.Current.CancellationToken);

        _ripper.ReportProgress("https://a.test/1", 2, 10, totalCurrent: 5, totalTotal: 15);

        var envelopes = await ReceivedAsync(count: 2);
        var rip = Assert.Single(envelopes, e => e.EventType == WsEventType.RipProgressChange)
                        .Payload.Deserialize<RipProgressChangedEvent>()!;
        Assert.Equal(("https://a.test/1", 2, 10), (rip.Url, rip.Current, rip.Total));

        var total = Assert.Single(envelopes, e => e.EventType == WsEventType.ProgressChange)
                          .Payload.Deserialize<ProgressChangedEvent>()!;
        Assert.Equal((5, 15), (total.Current, total.Total));

        await _service.StopAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>The first <paramref name="count"/> envelopes after the log level one every client gets first.</summary>
    private async Task<List<WsEnvelope>> ReceivedAsync(int count)
    {
        var deadline = DateTime.UtcNow + Timeout;
        while (_socket.Sent.Count < count + 1)
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException($"Got {_socket.Sent.Count - 1} of {count} events");
            }

            await Task.Delay(5, TestContext.Current.CancellationToken);
        }

        return _socket.Sent.Skip(1).Take(count).Select(json => JsonSerializer.Deserialize<WsEnvelope>(json)!).ToList();
    }

    private sealed class EventRipper : NotImplementedRipperSingleton
    {
        public override event Action<int, int>? ProgressChanged;
        public override event Action<string, int, int>? RipProgressChanged;

        public void ReportProgress(string url, int current, int total, int totalCurrent, int totalTotal)
        {
            RipProgressChanged?.Invoke(url, current, total);
            ProgressChanged?.Invoke(totalCurrent, totalTotal);
        }

        public override Task StopAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
