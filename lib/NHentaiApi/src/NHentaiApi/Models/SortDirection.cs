namespace NHentaiApi.Models;

public enum SortDirection
{
    Ascending,
    Descending,
}

public static class SortDirectionExtensions
{
    public static string ToSortDirection(this SortDirection direction)
    {
        return direction switch
        {
            SortDirection.Ascending => "asc",
            SortDirection.Descending => "desc",
            _ => throw new ArgumentOutOfRangeException(nameof(direction), direction, null)
        };
    }
}
