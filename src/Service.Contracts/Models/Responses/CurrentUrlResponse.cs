namespace NicheImageRipper.Service.Models.Responses;

/// <param name="Url">URL being ripped (the one that started first when several are), or null when idle</param>
public record CurrentUrlResponse(string? Url);
