namespace NicheImageRipper.Service.Models.Responses;

/// <summary>The URLs being ripped, in the order they started.</summary>
/// <param name="Rips">One entry per URL being ripped; empty when idle.</param>
/// <param name="Paused">Whether ripping is paused. Applies to every rip.</param>
public record ActiveRipsResponse(List<ActiveRip> Rips, bool Paused);

/// <summary>A URL being ripped and how far it's got.</summary>
/// <param name="Url">The URL being ripped.</param>
/// <param name="Current">Files done so far.</param>
/// <param name="Total">Files to download; 0 while the URL is still being parsed.</param>
public record ActiveRip(string Url, int Current, int Total);
