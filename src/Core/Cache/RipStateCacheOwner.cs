using NicheImageRipper.Core.FileDownloading;
using NicheImageRipper.Sdk.Cache;

namespace NicheImageRipper.Core.Cache;

internal sealed class RipStateCacheOwner : ICacheOwner
{
    public static void ClearCache()
    {
        RipResumeStore.ClearAll();
    }
}