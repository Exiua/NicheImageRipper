namespace NHentaiApi.Models;

public enum GallerySort
{
    Date,
    Popular,
    PopularToday,
    PopularWeek,
    PopularMonth,

    // Only valid for tagged galleries: galleries with an open suggestion to add the tag
    Pending,
    PendingAge,
    PendingVotes,
}

public static class GallerySortExtensions
{
    public static string ToGallerySort(this GallerySort sort)
    {
        return sort switch
        {
            GallerySort.Date => "date",
            GallerySort.Popular => "popular",
            GallerySort.PopularToday => "popular-today",
            GallerySort.PopularWeek => "popular-week",
            GallerySort.PopularMonth => "popular-month",
            GallerySort.Pending => "pending",
            GallerySort.PendingAge => "pending-age",
            GallerySort.PendingVotes => "pending-votes",
            _ => throw new ArgumentOutOfRangeException(nameof(sort), sort, null)
        };
    }
}
