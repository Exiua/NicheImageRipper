using NicheImageRipper.Sdk.DataStructures;

namespace NicheImageRipper.SiteModules.Modules.Telegram;

public class TelegramLinkInfo : ILinkInfoProvider
{
    public const string TelegramValue = "telegram";
    public static readonly LinkInfo Telegram = LinkInfoRegistry.Register(TelegramValue);
}
