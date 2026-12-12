using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace NicheImageRipper.Gui.Models;

public sealed class LogEntryModel
{
    public DateTimeOffset? Timestamp { get; set; }

    public string? Level { get; set; }

    [JsonPropertyName("message")]
    public string? Message { get; set; }

    [JsonPropertyName("MessageTemplate")]
    public string? MessageTemplate { get; set; }

    public string? Exception { get; set; }

    /// <summary>The rip worker that wrote it, or null if it wasn't written during a rip.</summary>
    public int? Worker { get; set; }

    /// <summary>The URL being ripped when it was written, or null outside a rip.</summary>
    public string? RipUrl { get; set; }

    public Dictionary<string, object>? Properties { get; set; }
}