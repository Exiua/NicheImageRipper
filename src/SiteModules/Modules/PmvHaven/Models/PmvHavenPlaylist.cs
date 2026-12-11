using System.Text.Json.Serialization;

namespace NicheImageRipper.SiteModules.Modules.PmvHaven.Models;

public sealed class PmvHavenPlaylist
{
    [JsonPropertyName("_id")]
    public string Id { get; init; } = "";

    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public string Owner { get; init; } = "";
    public string OwnerUsername { get; init; } = "";
    public string? OwnerId { get; init; }
    public string? OwnerAvatarUrl { get; init; }

    /// <summary>
    ///     IDs of every video in the playlist
    /// </summary>
    public List<string> Videos { get; init; } = [];

    /// <summary>
    ///     Details for the videos on the requested page
    /// </summary>
    public List<PmvHavenPlaylistVideo> VideoDetails { get; init; } = [];

    public int ValidVideoCount { get; init; }
    public bool IsPublic { get; init; }
    public bool AutoGenerateThumbnail { get; init; }
    public string? Thumbnail { get; init; }
    public string? ThumbnailUrl { get; init; }
    public List<string> VideoThumbnails { get; init; } = [];
    public List<string> Sites { get; init; } = [];
    public long Views { get; init; }
    public int Likes { get; init; }
    public int Dislikes { get; init; }
    public List<string> LikedBy { get; init; } = [];
    public List<string> DislikedBy { get; init; } = [];
    public double WeightedLikes { get; init; }
    public double WeightedDislikes { get; init; }
    public double BayesianRating { get; init; }
    public bool UserLiked { get; init; }
    public bool UserDisliked { get; init; }
    public DateTimeOffset? CreatedAt { get; init; }
    public DateTimeOffset? UpdatedAt { get; init; }

    [JsonPropertyName("__v")]
    public int Version { get; init; }
}
