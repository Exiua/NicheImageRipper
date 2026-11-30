using System.Text.Json.Serialization;

namespace NHentaiApi.Models;

public class TaxonomyComment
{
    [JsonPropertyName("id")] public Guid Id { get; set; }

    [JsonPropertyName("body")] public string? Body { get; set; }

    [JsonPropertyName("author")] public PublicUser? Author { get; set; }

    [JsonPropertyName("created_at")] public DateTimeOffset CreatedAt { get; set; }

    [JsonPropertyName("can_delete")] public bool CanDelete { get; set; }

    [JsonPropertyName("link_previews")] public List<LinkPreview> LinkPreviews { get; set; } = [];
}
