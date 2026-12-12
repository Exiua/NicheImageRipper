using Serilog.Context;
using Serilog.Events;

namespace NicheImageRipper.Core.Logging;

/// <summary>
///     Tags every log event written during a rip with the worker running it, so logs of concurrent rips can be told
///     apart or filtered to one worker. Hosts need <c>Enrich.FromLogContext()</c> for the tags to reach their sinks.
/// </summary>
public static class RipLogContext
{
    /// <summary>The worker's number, from 1 to MaxConcurrentRips (int).</summary>
    public const string WorkerProperty = "RipWorker";

    /// <summary>The URL the worker is ripping (string).</summary>
    public const string UrlProperty = "RipUrl";

    /// <summary>
    ///     A prefix such as <c>[W1] </c> for output templates (<c>{RipTag}{Message:lj}</c>); events from outside a rip
    ///     don't have it, so it renders as nothing for them.
    /// </summary>
    public const string TagProperty = "RipTag";

    /// <summary>Serilog's default console template with each rip's worker tag before the message.</summary>
    public const string ConsoleTemplate =
        "[{Timestamp:HH:mm:ss} {Level:u3}] {" + TagProperty + "}{Message:lj}{NewLine}{Exception}";

    /// <summary>Serilog's default file template with each rip's worker tag before the message.</summary>
    public const string FileTemplate =
        "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {" + TagProperty + "}{Message:lj}{NewLine}{Exception}";

    /// <summary>The prefix <see cref="TagProperty"/> holds for <paramref name="worker"/>.</summary>
    public static string Tag(int worker) => $"[W{worker}] ";

    /// <summary>Tags log events written until the returned handle is disposed, including from awaited work.</summary>
    public static IDisposable Push(int worker, string url)
    {
        var workerProperty = LogContext.PushProperty(WorkerProperty, worker);
        var urlProperty = LogContext.PushProperty(UrlProperty, url);
        var tagProperty = LogContext.PushProperty(TagProperty, Tag(worker));
        return new Handles(tagProperty, urlProperty, workerProperty);
    }

    /// <summary>The worker that wrote <paramref name="logEvent"/>, or null if it wasn't written during a rip.</summary>
    public static int? WorkerOf(LogEvent logEvent) =>
        logEvent.Properties.TryGetValue(WorkerProperty, out var value) && value is ScalarValue { Value: int worker }
            ? worker
            : null;

    /// <summary>The URL being ripped when <paramref name="logEvent"/> was written, or null outside a rip.</summary>
    public static string? UrlOf(LogEvent logEvent) =>
        logEvent.Properties.TryGetValue(UrlProperty, out var value) && value is ScalarValue { Value: string url }
            ? url
            : null;

    private sealed class Handles(params IDisposable[] handles) : IDisposable
    {
        // Disposed in reverse, as LogContext expects
        public void Dispose()
        {
            foreach (var handle in handles)
            {
                handle.Dispose();
            }
        }
    }
}
