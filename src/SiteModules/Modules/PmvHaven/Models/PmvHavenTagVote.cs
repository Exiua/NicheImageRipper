using System.Text.Json.Serialization;

namespace NicheImageRipper.SiteModules.Modules.PmvHaven.Models;

public sealed class PmvHavenTagVote
{
    [JsonPropertyName("_id")]
    public string Id { get; init; } = "";

    public string Tag { get; init; } = "";
    public List<string> Upvotes { get; init; } = [];
    public List<string> Downvotes { get; init; } = [];
}
