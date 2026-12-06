namespace NicheImageRipper.SiteModules.Modules.Comix.Models;

public sealed class ComixChapterPage
{
    public List<ComixChapter> Items { get; init; } = [];
    public ComixPageMeta Meta { get; init; } = new();
}
