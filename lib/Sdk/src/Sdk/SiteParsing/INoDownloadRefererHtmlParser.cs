namespace NicheImageRipper.Sdk.SiteParsing;

/// <summary>
///     Marks a parser whose file downloads must not send a referer header at all (not even an empty one). A
///     <see cref="DataStructures.FileLink"/> with its own <see cref="DataStructures.FileLink.Referer"/> still sends it.
///     Only affects downloads; requests made while parsing keep the site's referer.
/// </summary>
public interface INoDownloadRefererHtmlParser : IHtmlParser;
