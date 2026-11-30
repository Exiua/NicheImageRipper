namespace NHentaiApi.Models;

public enum TagSort
{
    Name,
    Popular,
}

public static class TagSortExtensions
{
    public static string ToTagSort(this TagSort sort)
    {
        return sort switch
        {
            TagSort.Name => "name",
            TagSort.Popular => "popular",
            _ => throw new ArgumentOutOfRangeException(nameof(sort), sort, null)
        };
    }
}
