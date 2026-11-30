using System.Text.Json.Serialization;

namespace NHentaiApi.Models;

public class TaxonomyLinkServices
{
    [JsonPropertyName("enabled")] public bool Enabled { get; set; }

    [JsonPropertyName("mastodon_instances")] public List<string> MastodonInstances { get; set; } = [];

    [JsonPropertyName("misskey_instances")] public List<string> MisskeyInstances { get; set; } = [];
}
