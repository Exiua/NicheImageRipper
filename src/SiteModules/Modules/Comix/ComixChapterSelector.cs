using System.Globalization;
using NicheImageRipper.SiteModules.Modules.Comix.Models;

namespace NicheImageRipper.SiteModules.Modules.Comix;

/// <summary>The upload picked for one chapter, and the label its pages are named with.</summary>
public sealed record ComixChapterPick(ComixChapter Chapter, string Label);

/// <param name="Picks">One upload per chapter, oldest chapter first.</param>
/// <param name="Skipped">Labels of chapters left out because no allowed group uploaded them.</param>
public sealed record ComixChapterSelection(List<ComixChapterPick> Picks, List<string> Skipped);

/// <summary>
///     Picks which upload of each chapter to rip when several groups uploaded it.
/// </summary>
/// <remarks>
///     <para>
///         Uploads are first sorted into chapters ("slots"). Uploads with the same number are normally the same
///         chapter, unless one uploader has several of them: a group doesn't upload a chapter twice, so that means
///         numbering restarts each volume, or several extras share a number. Those uploads are then told apart by
///         volume. Uploads without a volume take the volumes their uploader has no upload in, in upload order, and
///         any left over (e.g. extras) become further chapters after the numbered volumes.
///     </para>
///     <para>
///         For each slot, an upload already ripped wins, so update rips never re-download a chapter from another
///         group. Otherwise, with a series entry in the settings, only allowed groups are considered, falling back per
///         <see cref="ComixSeriesGroups.Fallback"/>. Ties go to: an upload Comix marks official, then the official
///         group, then the group the previous chapter came from (so a series doesn't flip between translations), then
///         the group with uploads of the most chapters in the series, then the most votes, then the newest upload.
///     </para>
/// </remarks>
public static class ComixChapterSelector
{
    private const int OfficialGroupId = 10702;

    /// <summary>Stands in for the volume of a slot that isn't split by volume.</summary>
    private const int NoVolume = int.MaxValue;

    public static ComixChapterSelection Select(IEnumerable<ComixChapter> chapters, ComixSeriesGroups? groups,
                                               IReadOnlySet<int> knownChapterIds)
    {
        var slots = GetSlots(chapters);
        var coverage = slots.SelectMany(s => s.Uploads.Select(UploaderKey).OfType<string>().Distinct())
                            .CountBy(key => key)
                            .ToDictionary();
        var picks = new List<ComixChapterPick>();
        var skipped = new List<string>();
        string? previous = null;
        foreach (var slot in slots)
        {
            var pick = slot.Uploads.Where(c => knownChapterIds.Contains(c.Id)).MinBy(c => c.Id) ??
                       Choose(slot.Uploads, groups, previous, coverage);
            if (pick is null)
            {
                skipped.Add(slot.GetLabel(null));
                continue;
            }

            previous = UploaderKey(pick) ?? previous;
            picks.Add(new ComixChapterPick(pick, slot.GetLabel(pick)));
        }

        return new ComixChapterSelection(picks, skipped);
    }

    /// <summary>Who uploaded a chapter: its group, or the user for uploads without one. Null when neither is known.</summary>
    public static string? UploaderKey(ComixChapter chapter) =>
        chapter.Group?.Id is { } groupId ? $"group:{groupId}" :
        chapter.Creator?.Id is { } userId ? $"user:{userId}" : null;

    private static ComixChapter? Choose(List<ComixChapter> uploads, ComixSeriesGroups? groups, string? previous,
                                        Dictionary<string, int> coverage)
    {
        var candidates = groups is null ? uploads : uploads.Where(groups.Allows).ToList();
        if (candidates.Count == 0)
        {
            if (groups?.Fallback == ComixGroupFallback.Skip)
            {
                return null;
            }

            candidates = uploads;
        }

        return candidates.OrderByDescending(c => c.IsOfficial)
                         .ThenByDescending(c => c.Group?.Id == OfficialGroupId)
                         .ThenByDescending(c => previous is not null && UploaderKey(c) == previous)
                         .ThenByDescending(c => UploaderKey(c) is { } key ? coverage[key] : 0)
                         .ThenByDescending(c => c.Votes)
                         .ThenByDescending(c => c.Id)
                         .FirstOrDefault();
    }

    private static List<Slot> GetSlots(IEnumerable<ComixChapter> chapters)
    {
        var slots = new List<Slot>();
        foreach (var bucket in chapters.GroupBy(c => c.Number))
        {
            var uploads = bucket.ToList();
            var byUploader = uploads.GroupBy(c => UploaderKey(c) ?? $"upload:{c.Id}").ToList();
            if (byUploader.All(g => g.Count() == 1))
            {
                slots.Add(new Slot(bucket.Key, NoVolume, 0, uploads));
                continue;
            }

            var volumes = uploads.Where(c => c.Volume > 0).Select(c => c.Volume).Distinct().Order().ToList();
            var keyed = byUploader.SelectMany(uploader =>
            {
                var withVolume = uploader.Where(c => c.Volume > 0)
                                         .GroupBy(c => c.Volume)
                                         .SelectMany(volume => volume.OrderBy(c => c.Id)
                                                                     .Select((c, i) => (Volume: volume.Key,
                                                                         Ordinal: i, Chapter: c)));
                var free = volumes.Except(uploader.Select(c => c.Volume)).ToList();
                var withoutVolume = uploader.Where(c => c.Volume <= 0)
                                            .OrderBy(c => c.Id)
                                            .Select((c, i) => i < free.Count
                                                ? (Volume: free[i], Ordinal: 0, Chapter: c)
                                                : (Volume: NoVolume, Ordinal: i - free.Count, Chapter: c));
                return withVolume.Concat(withoutVolume);
            });
            slots.AddRange(keyed.GroupBy(x => (x.Volume, x.Ordinal))
                                .Select(g => new Slot(bucket.Key, g.Key.Volume, g.Key.Ordinal,
                                    g.Select(x => x.Chapter).ToList())));
        }

        return slots.OrderBy(s => s.Number).ThenBy(s => s.Volume).ThenBy(s => s.Ordinal).ToList();
    }

    private sealed record Slot(double Number, int Volume, int Ordinal, List<ComixChapter> Uploads)
    {
        /// <summary>
        ///     <c>12.5</c>, <c>3-12.5</c> with a volume, and <c>0_2</c> for the second of several chapters sharing a
        ///     number and volume.
        /// </summary>
        public string GetLabel(ComixChapter? pick)
        {
            var volume = Volume != NoVolume ? Volume : pick?.Volume ?? 0;
            var number = Number.ToString(CultureInfo.InvariantCulture);
            var label = volume > 0 ? $"{volume}-{number}" : number;
            return Ordinal > 0 ? $"{label}_{Ordinal + 1}" : label;
        }
    }
}
