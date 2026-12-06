namespace NicheImageRipper.SiteModules.Modules.Comix.Models;

public sealed class ComixResponse<T>
{
    public T Result { get; init; } = default!;
}
