using System.Text.Json;
using System.Text.Json.Serialization;

namespace FantiaApiClient.Models;

/// <summary>
/// Blog bodies are stored as a Quill delta (<c>{"ops":[{"insert": ...}]}</c>). Text ops insert a string; images
/// insert an object such as <c>{"fantiaImage": {"id": ..., "url": ..., "original_url": ...}}</c>.
/// </summary>
public sealed class BlogDelta
{
    [JsonPropertyName("ops")]
    public List<BlogOp> Ops { get; set; } = [];

    public static BlogDelta? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<BlogDelta>(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Plain text of the blog, images omitted.</summary>
    public string GetText() =>
        string.Concat(Ops.Where(op => op.Insert.ValueKind == JsonValueKind.String)
                         .Select(op => op.Insert.GetString()));

    /// <summary>Image URLs embedded in the blog, preferring the original-size URL. Relative URLs are returned as-is.</summary>
    public IEnumerable<string> GetImageUrls()
    {
        foreach (var op in Ops)
        {
            if (op.Insert.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            if (op.Insert.TryGetProperty("fantiaImage", out var image))
            {
                var url = GetString(image, "original_url") ?? GetString(image, "url");
                if (url is not null)
                {
                    yield return url;
                }
            }
            else if (op.Insert.TryGetProperty("image", out var plain) && plain.ValueKind == JsonValueKind.String)
            {
                yield return plain.GetString()!;
            }
        }
    }

    private static string? GetString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}

public sealed class BlogOp
{
    [JsonPropertyName("insert")]
    public JsonElement Insert { get; set; }

    [JsonPropertyName("attributes")]
    public JsonElement? Attributes { get; set; }
}
