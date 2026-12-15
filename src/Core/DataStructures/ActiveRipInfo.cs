namespace NicheImageRipper.Core.DataStructures;

/// <summary>A URL being ripped and how far it's got.</summary>
/// <param name="Url">The URL being ripped.</param>
/// <param name="Current">Files done so far.</param>
/// <param name="Total">Files to download; 0 while the URL is still being parsed.</param>
/// <param name="Worker">Which worker rips it, from 1 to MaxConcurrentRips; its log events are tagged with it.</param>
/// <param name="Failed">
///     Whether the rip failed every attempt, leaving its worker waiting for a restart (RestartRip) while the other
///     rips go on.
/// </param>
/// <param name="Error">Why the rip failed, while <paramref name="Failed"/>.</param>
public record ActiveRipInfo(string Url, int Current, int Total, int Worker, bool Failed = false, string? Error = null);
