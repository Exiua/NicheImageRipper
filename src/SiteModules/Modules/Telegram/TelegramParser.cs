using NicheImageRipper.Sdk.Configuration;
using NicheImageRipper.Sdk.DataStructures;
using NicheImageRipper.Sdk.Enums;
using NicheImageRipper.Sdk.Exceptions;
using NicheImageRipper.Sdk.SiteParsing;
using TL;
using WebDriver = NicheImageRipper.Sdk.Driver.WebDriver;

namespace NicheImageRipper.SiteModules.Modules.Telegram;

/// <summary>
///     Rips the photos and files posted in a Telegram channel or group, through the account in the <c>telegram</c>
///     site config (see <see cref="TelegramClientProvider"/>). A chat is queued by link, or by title with the
///     <c>telegram</c> keyword (see <see cref="TelegramInputExpander"/>).
/// </summary>
public class TelegramParser : HtmlParser, IMultiSiteHtmlParser, INormalizingHtmlParser, ICustomSettingsHtmlParser,
                              IUpdatableHtmlParser, IInteractiveLoginHtmlParser
{
    public static string ParserName => "telegram";
    public static string[] SupportedUrls { get; } = ["https://t.me/"];

    // Sites are looked up by the host's second-level label, which for t.me is "t"
    public static string[] AdditionalParserNames { get; } = ["t"];
    public static Type CustomSettingsType => typeof(TelegramSettings);
    public static ISiteLoginHandler LoginHandler { get; } = new TelegramLoginHandler();
    protected override bool RequiresNavigation => false;

    public static IReadOnlyList<(string Pattern, UrlMatchKind Kind)> NormalizationPatterns { get; } =
    [
        ("t.me", UrlMatchKind.StartsWith), (".t.me", UrlMatchKind.EndsWith),
        ("telegram.me", UrlMatchKind.StartsWith), (".telegram.me", UrlMatchKind.EndsWith),
        ("telegram.dog", UrlMatchKind.StartsWith), (".telegram.dog", UrlMatchKind.EndsWith),
    ];

    // Messages are only added, so an update only pages back to the newest message seen last time
    public static GalleryUpdateStrategy DefaultUpdateStrategy => GalleryUpdateStrategy.NewItemsOnly;

    public static GalleryUpdateStrategy[] SupportedUpdateStrategies =>
        [GalleryUpdateStrategy.NewItemsOnly, GalleryUpdateStrategy.FullDiff];

    public GalleryUpdateContext? UpdateContext { get; set; }

    private const int HistoryPageSize = 100;
    private const int AlbumMaxSize = 10;
    private static readonly TimeSpan HistoryPageDelay = TimeSpan.FromMilliseconds(500);

    public TelegramParser(WebDriver driver, Dictionary<string, string> requestHeaders,
                          FilenameScheme filenameScheme = FilenameScheme.Original) : base(driver, requestHeaders,
        IHtmlParser.GetFilenameScheme<TelegramParser>(filenameScheme))
    {
    }

    /// <summary>
    ///     Gets the media of every message in the chat, oldest first, or of the single message (and the rest of its
    ///     album) a message link points to. Each file links to its message, which the download fetches it through. The
    ///     update cursor is the newest message id seen.
    /// </summary>
    public override async Task<RipInfo> Parse(CancellationToken cancellationToken = default)
    {
        if (!TelegramLink.TryParse(GivenUrl, out var link))
        {
            throw new RipperException($"Not a Telegram chat or message link: {GivenUrl}");
        }

        var settings = SiteSettings.Read<TelegramSettings>(ParserName);
        var client = await TelegramClientProvider.GetClientAsync(cancellationToken);
        var chat = await TelegramClientProvider.ResolveChatAsync(link.ChatLink, cancellationToken);
        // Public chats reached by username may not be joined, so they can only be found by username again
        var chatLink = link.Kind == TelegramChatKind.Username ? link.ChatLink : TelegramLink.ForChat(chat);
        Logger.Debug("Ripping Telegram chat {Title} ({Link})", chat.Title, chatLink);

        var media = new List<(int Id, TelegramMedia Media)>();
        var newestId = 0;
        if (link.MessageId is { } messageId)
        {
            foreach (var message in await GetMessageWithAlbumAsync(client, chat, messageId))
            {
                Add(message);
            }
        }
        else
        {
            var minId = UpdateContext is { Strategy: GalleryUpdateStrategy.NewItemsOnly, PreviousCursor: { } cursor } &&
                        int.TryParse(cursor, out var previousNewest)
                ? previousNewest
                : 0;
            newestId = minId;
            for (var offsetId = 0;;)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var page = await client.Messages_GetHistory(chat, offset_id: offsetId, limit: HistoryPageSize,
                    min_id: minId);
                if (page.Messages.Length == 0)
                {
                    break;
                }

                foreach (var message in page.Messages)
                {
                    Add(message);
                }

                offsetId = page.Messages[^1].ID;
                Logger.Debug("Found {Count} files so far in {Title} (at message {MessageId})", media.Count,
                    chat.Title, offsetId);
                await Task.Delay(HistoryPageDelay, cancellationToken);
            }
        }

        Logger.Information("Found {Count} files in Telegram chat {Title}", media.Count, chat.Title);
        var files = new List<StringFileLinkWrapper>(media.Count);
        foreach (var (id, file) in media.OrderBy(m => m.Id))
        {
            var url = (chatLink with { MessageId = id }).ToString();
            TelegramClientProvider.CacheMedia(url, file);
            files.Add(FileLink.WithFilename(url, file.Filename, FilenameScheme, index: files.Count,
                linkInfo: TelegramLinkInfo.Telegram, filenameCleaning: FilenameCleaning.Full));
        }

        var ripInfo = await RipInfo.FromUrlListAsync(files, chat.Title, FilenameScheme);
        if (link.MessageId is null)
        {
            ripInfo.UpdateCursor = newestId.ToString();
        }

        return ripInfo;

        void Add(MessageBase message)
        {
            newestId = Math.Max(newestId, message.ID);
            if (TelegramMedia.From(message, settings.SkipStickers) is { } found)
            {
                media.Add((message.ID, found));
            }
        }
    }

    /// <summary>
    ///     Normalizes chat and message links to <c>https://t.me/...</c> (dropping web preview <c>/s/</c>, topic ids and
    ///     query strings), so the same chat is always queued and stored under one URL.
    /// </summary>
    public static string NormalizeUrl(string url)
    {
        return TelegramLink.TryParse(url, out var link) ? link.ToString() : url;
    }

    /// <summary>The message, plus the other messages of its album (sent together, and so given nearby ids).</summary>
    private static async Task<List<MessageBase>> GetMessageWithAlbumAsync(WTelegram.Client client, ChatBase chat,
                                                                          int messageId)
    {
        var messages = await client.GetMessages(chat, new InputMessageID { id = messageId });
        if (messages.Messages.FirstOrDefault(m => m.ID == messageId) is not Message { grouped_id: not 0 } message)
        {
            return [..messages.Messages.Where(m => m.ID == messageId)];
        }

        var nearby = Enumerable.Range(messageId - AlbumMaxSize + 1, AlbumMaxSize * 2 - 1)
                               .Where(id => id > 0)
                               .Select(InputMessage (id) => new InputMessageID { id = id })
                               .ToArray();
        var album = await client.GetMessages(chat, nearby);
        return [..album.Messages.Where(m => m is Message { grouped_id: var groupedId } && groupedId == message.grouped_id)];
    }
}
