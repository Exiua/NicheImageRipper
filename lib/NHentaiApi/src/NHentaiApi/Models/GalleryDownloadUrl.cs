using System.Text.Json.Serialization;

namespace NHentaiApi.Models;

public class GalleryDownloadUrl
{
    private DateTimeOffset? _expiresAtDate;

    [JsonPropertyName("url")]
    public string? Url { get; set; }

    [JsonPropertyName("expires_at")]
    public long ExpiresAt { get; set; }

    [JsonIgnore]
    public DateTimeOffset ExpiresAtDate
    {
        get
        {
            return _expiresAtDate ??= DateTimeOffset.FromUnixTimeSeconds(ExpiresAt);
        }
    }
}
