using System.Text.Json;
using System.Text.Json.Serialization;

namespace NicheImageRipper.Sdk.Configuration;

public class SiteConfig
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Credentials? Login { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Key { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string[]? Cookies { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SettingsOverride? Overrides { get; set; }
    /// <summary>
    ///     Command run after a rip: the program (a path, or a name on PATH), then its arguments, with quotes around
    ///     parts that contain spaces. <c>$1</c> is replaced with the rip's folder; without it, the folder is the last
    ///     argument.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PostProcessScript { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JsonElement? Custom { get; set; }   // the parser deserializes its own shape
}