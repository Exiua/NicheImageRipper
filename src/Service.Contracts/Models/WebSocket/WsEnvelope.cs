using System.Text.Json;
using System.Text.Json.Serialization;

namespace NicheImageRipper.Service.Models.WebSocket;

public sealed class WsEnvelope
{
    public required WsEventType EventType { get; set; }
    /// <summary>Event data; left out for events that carry none, such as <see cref="WsEventType.QueueUpdate"/>.</summary>
    // An unset JsonElement can't be serialized, so it has to be skipped rather than written as null
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement Payload { get; set; }
}

/// <summary>Progress across every rip in progress: the files done and to download, summed over all of them.</summary>
public sealed class ProgressChangedEvent
{
    public int Current { get; set; }
    public int Total { get; set; }
}

/// <summary>Progress of one rip.</summary>
public sealed class RipProgressChangedEvent
{
    /// <summary>The URL being ripped.</summary>
    public required string Url { get; set; }

    public int Current { get; set; }

    /// <summary>Files to download; 0 while the URL is still being parsed.</summary>
    public int Total { get; set; }
}

public sealed class LogLevelChangedEvent
{
    public WsLogLevel LogLevel { get; set; }
}
