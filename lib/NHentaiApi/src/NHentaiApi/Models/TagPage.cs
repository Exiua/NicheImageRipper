using System.Text.Json.Serialization;

namespace NHentaiApi.Models;

public class TagPage : PagedResult<GalleryTag>
{
    /// <summary>
    /// Maps each starting letter to its page numbers, when the API includes it.
    /// </summary>
    [JsonPropertyName("alphabet")] public Dictionary<string, List<int>?>? Alphabet { get; set; }
}
