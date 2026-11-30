using System.Text.Json.Serialization;

namespace NHentaiApi.Models;

public class SiteConfig : CdnConfig
{
    [JsonPropertyName("announcement")] public Announcement? Announcement { get; set; }
}
