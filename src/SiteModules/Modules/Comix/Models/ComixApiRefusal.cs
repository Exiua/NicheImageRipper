using System.Text.Json;

namespace NicheImageRipper.SiteModules.Modules.Comix.Models;

/// <summary>The body of a refused API call, e.g. <c>{"error": "captcha_required"}</c> or <c>{"code": "key_retired"}</c>.</summary>
public sealed class ComixApiRefusal
{
    public JsonElement? Code { get; init; }
    public string? Error { get; init; }

    public string? CodeText => Code?.ValueKind switch
    {
        JsonValueKind.String => Code.Value.GetString(),
        JsonValueKind.Number => Code.Value.GetRawText(),
        _ => null
    };
}
