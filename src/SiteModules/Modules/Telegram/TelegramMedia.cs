using TL;

namespace NicheImageRipper.SiteModules.Modules.Telegram;

/// <summary>A message's downloadable file: a <see cref="TL.Document"/> or a <see cref="TL.Photo"/>.</summary>
/// <param name="File">The document or photo, with the file reference needed to download it.</param>
/// <param name="Filename">
///     <c>&lt;messageId&gt;-&lt;original name&gt;</c>, or <c>&lt;messageId&gt;.&lt;ext&gt;</c> without one. The message id
///     keeps names unique (many chats repeat names like <c>video.mp4</c>) and sorts them in posting order.
/// </param>
public sealed record TelegramMedia(object File, string Filename)
{
    private static readonly Dictionary<string, string> MimeExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["image/jpeg"] = ".jpg",
        ["video/quicktime"] = ".mov",
        ["video/x-matroska"] = ".mkv",
        ["video/x-msvideo"] = ".avi",
        ["audio/mpeg"] = ".mp3",
        ["audio/ogg"] = ".ogg",
        ["application/x-tgsticker"] = ".tgs",
        ["application/x-rar-compressed"] = ".rar",
        ["application/vnd.rar"] = ".rar",
        ["application/x-7z-compressed"] = ".7z",
        ["text/plain"] = ".txt",
    };

    public static TelegramMedia? From(MessageBase messageBase, bool skipStickers)
    {
        if (messageBase is not Message message)
        {
            return null;
        }

        switch (message.media)
        {
            case MessageMediaDocument { document: Document document }:
            {
                if (skipStickers && document.attributes.Any(a =>
                        a is DocumentAttributeSticker or DocumentAttributeCustomEmoji))
                {
                    return null;
                }

                var name = document.Filename is { Length: > 0 } filename
                    ? $"{message.id}-{filename}"
                    : $"{message.id}{ExtensionFor(document.mime_type)}";
                return new TelegramMedia(document, name);
            }
            case MessageMediaPhoto { photo: Photo photo }:
                return new TelegramMedia(photo, $"{message.id}.jpg");
            default:
                return null;
        }
    }

    private static string ExtensionFor(string? mimeType)
    {
        if (string.IsNullOrEmpty(mimeType))
        {
            return "";
        }

        mimeType = mimeType.Split(';')[0].Trim();
        if (MimeExtensions.TryGetValue(mimeType, out var extension))
        {
            return extension;
        }

        var slash = mimeType.IndexOf('/');
        return slash < 0 ? "" : "." + mimeType[(slash + 1)..].Replace("x-", "");
    }
}
