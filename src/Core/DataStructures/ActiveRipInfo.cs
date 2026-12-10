namespace NicheImageRipper.Core.DataStructures;

/// <summary>A URL being ripped and how far it's got.</summary>
/// <param name="Url">The URL being ripped.</param>
/// <param name="Current">Files done so far.</param>
/// <param name="Total">Files to download; 0 while the URL is still being parsed.</param>
public record ActiveRipInfo(string Url, int Current, int Total);
