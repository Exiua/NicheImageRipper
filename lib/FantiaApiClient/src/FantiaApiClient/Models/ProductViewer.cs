using System.Text.Json;
using System.Text.Json.Serialization;

namespace FantiaApiClient.Models;

// Shapes taken from the site's viewer script (fantia-viewer). Page objects are left raw because their exact
// shape has not been confirmed yet.

public sealed class ViewerContentSummaryResponse
{
    [JsonPropertyName("summary")]
    public ViewerContentSummary? Summary { get; set; }

    [JsonPropertyName("options")]
    public JsonElement? Options { get; set; }

    [JsonPropertyName("fanclub_products_url")]
    public string? FanclubProductsUrl { get; set; }
}

public sealed class ViewerContentSummary
{
    [JsonPropertyName("page_count")]
    public int PageCount { get; set; }
}

public sealed class ViewerContentPagesResponse
{
    [JsonPropertyName("pages")]
    public List<JsonElement> Pages { get; set; } = [];
}
