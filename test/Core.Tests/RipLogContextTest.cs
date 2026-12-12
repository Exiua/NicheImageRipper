using System.Collections.Concurrent;
using NicheImageRipper.Core.Logging;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Formatting.Display;

namespace NicheImageRipper.Core.Tests;

public class RipLogContextTest
{
    /// <summary>A logger like the apps', enriched from the log context, writing into a list.</summary>
    internal sealed class CapturingLogger : IDisposable
    {
        public ConcurrentQueue<LogEvent> Events { get; } = new();
        public Logger Logger { get; }

        public CapturingLogger()
        {
            Logger = new LoggerConfiguration().MinimumLevel.Verbose().Enrich.FromLogContext()
                                              .WriteTo.Sink(new Sink(Events)).CreateLogger();
        }

        public void Dispose() => Logger.Dispose();

        private sealed class Sink(ConcurrentQueue<LogEvent> events) : ILogEventSink
        {
            public void Emit(LogEvent logEvent) => events.Enqueue(logEvent);
        }
    }

    [Fact]
    public async Task EventsInsideTheContextAreTaggedIncludingAwaitedWork()
    {
        using var capture = new CapturingLogger();
        using (RipLogContext.Push(2, "https://a.test/1"))
        {
            await Task.Run(async () =>
            {
                await Task.Yield();
                capture.Logger.Information("downloading");
            }, TestContext.Current.CancellationToken);
        }

        capture.Logger.Information("outside");

        var (inside, outside) = (capture.Events.First(), capture.Events.Last());
        Assert.Equal(2, RipLogContext.WorkerOf(inside));
        Assert.Equal("https://a.test/1", RipLogContext.UrlOf(inside));
        Assert.Null(RipLogContext.WorkerOf(outside));
        Assert.Null(RipLogContext.UrlOf(outside));
    }

    [Fact]
    public void TagRendersOnlyForRipEvents()
    {
        using var capture = new CapturingLogger();
        using (RipLogContext.Push(3, "https://a.test/1"))
        {
            capture.Logger.Information("in a rip");
        }

        capture.Logger.Information("not in a rip");

        var formatter = new MessageTemplateTextFormatter($"{{{RipLogContext.TagProperty}}}{{Message:lj}}");
        var rendered = capture.Events.Select(e =>
        {
            var writer = new StringWriter();
            formatter.Format(e, writer);
            return writer.ToString();
        }).ToList();

        Assert.Equal(["[W3] in a rip", "not in a rip"], rendered);
    }
}
