using System.Text.Json.Serialization;

namespace NicheImageRipper.SiteModules.Modules.PmvHaven.Models;

public sealed class PmvHavenUser
{
    [JsonPropertyName("_id")]
    public string Id { get; init; } = "";

    public string Username { get; init; } = "";
    public string Bio { get; init; } = "";
    public string? AvatarUrl { get; init; }
    public string? BannerUrl { get; init; }
    public List<string> Ranks { get; init; } = [];
    public bool IsVerifiedCreator { get; init; }
    public DateTimeOffset? CreatedAt { get; init; }
}
