using System.Text.Json.Serialization;

namespace NHentaiApi.Models;

/// <summary>
/// A <c>result</c> list plus whichever pagination fields the endpoint returns.
/// </summary>
public class PagedResult<T>
{
    [JsonPropertyName("result")] public List<T> Result { get; set; } = [];

    [JsonPropertyName("num_pages")] public int? NumPages { get; set; }

    [JsonPropertyName("per_page")] public int? PerPage { get; set; }

    [JsonPropertyName("total")] public int? Total { get; set; }

    [JsonPropertyName("has_more")] public bool? HasMore { get; set; }
}
