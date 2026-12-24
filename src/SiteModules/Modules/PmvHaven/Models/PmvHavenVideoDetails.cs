using System.Text.Json;
using System.Text.Json.Serialization;

namespace NicheImageRipper.SiteModules.Modules.PmvHaven.Models;

/// <summary>
///     Full video document returned by <c>/api/videos/{id}</c>
/// </summary>
public sealed class PmvHavenVideoDetails : PmvHavenVideo
{
    public string Description { get; init; } = "";
    public List<string> Creator { get; init; } = [];
    public bool ThumbnailsTranscoded { get; init; }
    public DateTimeOffset? ThumbnailsTranscodedAt { get; init; }
    public bool ThumbnailExtractedFromVideo { get; init; }
    public bool ThumbnailIsCustom { get; init; }
    public double? PreviewClipStartTime { get; init; }
    public DateTimeOffset? PreviewGeneratedAt { get; init; }
    public double EngagementScore { get; init; }
    public int Favorites { get; init; }
    public bool HasMinVotes { get; init; }
    public string? Filename { get; init; }
    public long FileSize { get; init; }
    public string? ContentType { get; init; }
    public List<PmvHavenTimelineThumbnail> TimelineThumbnails { get; init; } = [];
    public int FunScriptLikes { get; init; }
    public List<string> FunScriptLikedBy { get; init; } = [];
    public List<JsonElement> UserFunScripts { get; init; } = [];
    [JsonConverter(typeof(StringOrListConverter))]
    public List<string> ContentCategory { get; init; } = [];
    public bool AgreedToTerms { get; init; }
    public bool AgeVerificationConsent { get; init; }
    public bool NoDeepfakeConsent { get; init; }
    public bool NoRevengePornConsent { get; init; }
    public List<JsonElement> Versions { get; init; } = [];
    public List<JsonElement> TranscodedVersions { get; init; } = [];
    public string TranscodingStatus { get; init; } = "";
    public DateTimeOffset? TranscodingCompletedAt { get; init; }
    public bool IsPublic { get; init; }
    public string? ModeratedBy { get; init; }
    public DateTimeOffset? ModeratedAt { get; init; }
    public string? RejectionReason { get; init; }
    public JsonElement? RemovalLog { get; init; }
    public string? DeletedBy { get; init; }
    public DateTimeOffset? DeletedAt { get; init; }
    public bool MovedToAISite { get; init; }
    public DateTimeOffset? MovedToAISiteAt { get; init; }
    public DateTimeOffset? ProcessingFailureNotifiedAt { get; init; }
    public bool RequiresTagCorrection { get; init; }
    public bool TagCorrectionSubmitted { get; init; }
    public DateTimeOffset? TagCorrectionSubmittedAt { get; init; }
    public bool RequiresAgeVerification { get; init; }
    public bool AgeVerificationSubmitted { get; init; }
    public DateTimeOffset? AgeVerificationSubmittedAt { get; init; }
    public bool EditLocked { get; init; }
    public string? EditLockedBy { get; init; }
    public DateTimeOffset? EditLockedAt { get; init; }
    public PmvHavenAgeEstimation? AgeEstimation { get; init; }
    public PmvHavenContentScan? SpeechScan { get; init; }
    public PmvHavenContentScan? CaptionScan { get; init; }
    public List<PmvHavenHlsVariant> HlsVariants { get; init; } = [];
    public DateTimeOffset? HlsStartedAt { get; init; }
    public DateTimeOffset? HlsCompletedAt { get; init; }
    public string? HlsMasterPlaylistKey { get; init; }
    public string? HlsMasterPlaylistUrl { get; init; }
    public List<PmvHavenTagVote> TagVotes { get; init; } = [];
    public List<PmvHavenTagVote> StarVotes { get; init; } = [];
    public List<PmvHavenTagVote> MusicVotes { get; init; } = [];
    public string? Phash { get; init; }
    public DateTimeOffset? PhashGeneratedAt { get; init; }
    public bool UploaderExists { get; init; }
    public bool IsLiked { get; init; }
    public bool IsDisliked { get; init; }
    public bool IsFavorited { get; init; }
    public bool IsWatchLater { get; init; }
    public DateTimeOffset? CreatedAt { get; init; }
    public DateTimeOffset? UpdatedAt { get; init; }

    [JsonPropertyName("__v")]
    public int Version { get; init; }
}
