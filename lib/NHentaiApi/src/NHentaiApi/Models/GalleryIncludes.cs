namespace NHentaiApi.Models;

/// <summary>
/// Optional data to embed in a <see cref="Gallery"/> response.
/// </summary>
[Flags]
public enum GalleryIncludes
{
    None = 0,
    Comments = 1 << 0,
    Related = 1 << 1,
    Favorite = 1 << 2,
    Suggestions = 1 << 3,
}

public static class GalleryIncludesExtensions
{
    public static string ToGalleryIncludes(this GalleryIncludes includes)
    {
        var values = new List<string>(4);
        if (includes.HasFlag(GalleryIncludes.Comments))
        {
            values.Add("comments");
        }

        if (includes.HasFlag(GalleryIncludes.Related))
        {
            values.Add("related");
        }

        if (includes.HasFlag(GalleryIncludes.Favorite))
        {
            values.Add("favorite");
        }

        if (includes.HasFlag(GalleryIncludes.Suggestions))
        {
            values.Add("suggestions");
        }

        return string.Join(',', values);
    }
}
