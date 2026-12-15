# Telegram

**Parser:** `TelegramParser` (`ParserName`: `telegram`, also registered as `t`, the site name Core derives from `t.me`)
**Sites:** https://t.me/ (`telegram.me` and `telegram.dog` normalized to it)
**Fetch method:** Telegram MTProto API through a logged-in user account (`WTelegramClient`); no browser (`RequiresNavigation => false`).
**Supported pages:** Channels and groups, whole or a single message (with the rest of its album):

- `https://t.me/<username>[/<message>]`: public chats; the account doesn't need to be in them.
- `https://t.me/c/<id>[/<message>]`: channels and supergroups the account is in.
- `https://t.me/?group=<id>[&post=<message>]`: basic (legacy) groups the account is in. Not a real Telegram link; Telegram has none for these.
- `https://t.me/?chat=<title>`: a chat the account is in, by title. Not a real Telegram link; what the `telegram` keyword queues.

## Setup

- Site config `telegram`: login username = the account's phone number (international format; not needed for QR code login), password = its two-step verification password (optional; asked for if needed and not set).
- Custom settings (`TelegramSettings`): `ApiId` and `ApiHash` from https://my.telegram.org/apps (required, else `ApiKeyRequired`); `LoginMethod` (`Code`, default, or `QrCode`); `SkipStickers` (default true).
- First use logs in, one of two ways:
  - `Code`: asks for the login code Telegram sends, through `UserPrompt.Current.AskForInputAsync` (a dialog in the GUI, a console prompt in the Tui).
  - `QrCode`: shows a QR code through `UserPrompt.Current.ShowQrCode` (a window in the GUI, block characters in the Tui) to scan in the Telegram app under Settings > Devices > Link Desktop Device. Telegram issues a new code about every 30 s and the shown one is replaced; closing the window cancels. A saved session is resumed first (for whichever account it's for), so the code only shows when there's no working session. Two-step verification is asked for after the scan, through WTelegram's config callback.
- The session is then kept in AppData `Telegram/WTelegram.session`, so login happens once. The Service can't prompt, so log in once from the GUI or Tui first.
- The GUI's site config editor can do this ahead of a rip (`IInteractiveLoginHtmlParser`, `TelegramLoginHandler`): the `telegram` entry shows the login status with **Log in** (uses the editor's unsaved values; a working saved session is resumed rather than asking again) and **Log out** (logs the session out on Telegram's side if connected, then deletes the session file; needed to switch accounts). Not shown in thin client mode, where the session lives on the Service's machine.

## Queue keyword

`TelegramInputExpander`: `telegram <chats...>` queues one URL per chat. Consecutive plain words form one title (`telegram My Group`); `"quoted titles"` split several in one line; `@username`, t.me links and bot API ids (`-100<id>`) are each their own chat. Titles are matched at rip time (`TelegramChatMatcher`): an exact (case-insensitive) title wins, otherwise a unique substring match; no match or several matches fails, listing candidates with their `t.me/c/<id>` links to queue instead.

## Quirks

- Each file's URL is its message link (`https://t.me/c/<id>/<message>`, or the username form for chats queued by username), with `LinkInfo` `telegram`. Telegram file references expire, so `TelegramDownloadStrategy` downloads through the message: it uses the media cached while parsing, and fetches the message again on retries and when nothing is cached (e.g. a resumed rip).
- Filenames: `<messageId>-<original name>` for documents with a name, `<messageId>.<ext from MIME type>` otherwise, `<messageId>.jpg` for photos. The message id keeps names unique and in posting order.
- Downloads write to `<file>.part` and are renamed when complete. Retries (up to 4 attempts): `FILE_REFERENCE_EXPIRED` immediately with a fresh message; `FLOOD_WAIT` up to 15 minutes; `-503`/`500` and I/O errors with backoff. Deleted messages and lost access report as not found.
- The client waits out `FLOOD_WAIT`s of up to 300 s itself (`FloodRetryThreshold`). History is paged 100 messages at a time with 500 ms between pages.
- Updatable (`IUpdatableHtmlParser`): default `NewItemsOnly` only pages back to the newest message id of the last rip (`UpdateCursor`, sent as `min_id`); `FullDiff` reads the whole history. Item keys are the message links.
- Only photos and documents (files, videos, audio, GIFs) are ripped; web page previews, polls, etc. are ignored.
- Helpers:
  - `TelegramLink`: parses and formats the link forms above.
  - `TelegramClientProvider`: the shared logged-in client, the joined-chat list (refetched once when an id isn't found) and username cache, the parse-time media cache, and WTelegram's log routed to Serilog.
  - `TelegramMedia`: picks a message's downloadable file and its filename.
