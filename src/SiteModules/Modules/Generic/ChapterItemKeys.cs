using NicheImageRipper.Sdk.Common.ExtensionMethods;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;

namespace NicheImageRipper.SiteModules.Modules.Generic;

/// <summary>
///     Item keys for updatable manga/comic series parsers. Each page is keyed by its chapter and position
///     (<c>chapter:{chapter}/{page}</c>), so an update rip can tell which chapters were already ripped and skip loading
///     them, and pages stay the same item when their image URLs move between CDN hosts.
/// </summary>
/// <remarks>The chapter part may contain <c>/</c> (e.g. a chapter path); the page index is after the last one.</remarks>
public sealed class ChapterItemKeys
{
    private const string Prefix = "chapter:";

    /// <summary>Item keys of the links the last parse returned, by URL.</summary>
    private readonly Dictionary<string, string> _keys = [];

    public void Clear() => _keys.Clear();

    /// <summary>
    ///     Records the keys of a chapter's pages, in page order. A URL seen before keeps its first key, as
    ///     <see cref="RipInfo"/> only keeps the first of repeated URLs.
    /// </summary>
    public void AddChapter(string chapter, IEnumerable<string> pageUrls)
    {
        foreach (var (i, url) in pageUrls.Enumerate())
        {
            _keys.TryAdd(url, Format(chapter, i));
        }
    }

    /// <summary>The key recorded for the link's URL, or the URL itself if it wasn't recorded.</summary>
    public string Get(FileLink link) => _keys.GetValueOrDefault(link.Url, link.Url);

    public static string Format(string chapter, int pageIndex) => $"{Prefix}{chapter}/{pageIndex}";

    /// <summary>A chapter from its page URL (absolute or relative): the path, so it survives a change of domain.</summary>
    public static string ChapterFromUrl(string url) => new Uri(UrlBase, url).AbsolutePath.Trim('/');

    private static readonly Uri UrlBase = new("https://localhost/");

    /// <summary>
    ///     Chapters to skip on this rip: those with pages among the items already ripped, on a
    ///     <see cref="GalleryUpdateStrategy.NewItemsOnly"/> update. Empty on first and full rips, and for
    ///     <see cref="GalleryUpdateStrategy.FullDiff"/>, which needs the whole gallery.
    /// </summary>
    public static HashSet<string> GetChaptersToSkip(GalleryUpdateContext? context) =>
        context?.Strategy == GalleryUpdateStrategy.NewItemsOnly ? GetKnownChapters(context) : [];

    /// <summary>Chapters with pages among the items already ripped.</summary>
    public static HashSet<string> GetKnownChapters(GalleryUpdateContext? context)
    {
        var chapters = new HashSet<string>();
        if (context is null)
        {
            return chapters;
        }

        foreach (var key in context.KnownItemKeys)
        {
            var pageSeparator = key.LastIndexOf('/');
            if (key.StartsWith(Prefix, StringComparison.Ordinal) && pageSeparator > Prefix.Length)
            {
                chapters.Add(key[Prefix.Length..pageSeparator]);
            }
        }

        return chapters;
    }
}
