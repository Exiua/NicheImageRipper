namespace NicheImageRipper.SiteModules.Modules.Comix.Models;

public sealed class ComixChapter
{
    public int Id { get; init; }
    public double Number { get; init; }
    public int Volume { get; init; }
    public int Votes { get; init; }
    public bool IsOfficial { get; init; }
    public ComixUploader? Group { get; init; }
    public ComixUploader? Creator { get; init; }
}
