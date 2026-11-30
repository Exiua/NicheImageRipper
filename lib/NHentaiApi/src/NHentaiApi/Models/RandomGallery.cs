using System.Text.Json.Serialization;

namespace NHentaiApi.Models;

public class RandomGallery
{
    [JsonPropertyName("id")] public int Id { get; set; }
}
