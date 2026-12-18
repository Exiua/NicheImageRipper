using System.Text.Json.Serialization;

namespace FantiaApiClient.Models;

public sealed class Plan
{
    [JsonPropertyName("id")]
    public long Id { get; set; }

    [JsonPropertyName("price")]
    public int Price { get; set; }

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("description")]
    public string? Description { get; set; }

    [JsonPropertyName("limit")]
    public int? Limit { get; set; }

    [JsonPropertyName("thumb")]
    public string? Thumb { get; set; }

    [JsonPropertyName("currency_code")]
    public string? CurrencyCode { get; set; }

    /// <summary>The logged-in user's relation to this plan. Only present on a fanclub's plan list.</summary>
    [JsonPropertyName("order")]
    public PlanOrder? Order { get; set; }

    [JsonIgnore]
    public bool IsJoined => Order?.Status == "joined";
}

public sealed class PlanOrder
{
    /// <summary>"joined" for the plan the user is subscribed to; otherwise e.g. "change".</summary>
    [JsonPropertyName("status")]
    public string? Status { get; set; }

    [JsonPropertyName("uri")]
    public string? Uri { get; set; }
}
