using System.Text.Json.Serialization;

namespace NHentaiApi.Models;

public class PublicUser : UserSummary
{
    [JsonPropertyName("is_superuser")] public bool IsSuperuser { get; set; }

    [JsonPropertyName("is_staff")] public bool IsStaff { get; set; }

    [JsonPropertyName("roles")] public List<string> Roles { get; set; } = [];
}
