using System.Text.Json.Serialization;

namespace NHentaiApi.Models;

public class NewTagIndexEntry
{
    [JsonPropertyName("tag")] public GalleryTag? Tag { get; set; }

    [JsonPropertyName("created_at")] public long CreatedAt { get; set; }

    [JsonPropertyName("pending_gts_count")] public int PendingGtsCount { get; set; }
}
