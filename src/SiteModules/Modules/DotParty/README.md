# DotParty

Kemono-style archive sites. All three parsers derive from the abstract `DotPartyParser` and share its logic.

## Shared behavior (`DotPartyParser`)

**Fetch method:** JSON API via HttpClient (`<domain>/api/v1/<service>/user/<id>/profile`, `/posts?o=<offset>`, `/post/<id>`); browser still navigates to the page (default `RequiresNavigation`)
**Supported pages:** Creator page `/<service>/user/<id>`

### Quirks

- Dir name: `<profile name> - (<service>)`.
- Posts are paged 50 at a time; every post is fetched individually. Requests use `RetryUntil` (5s delay for profile/pages, 15s for posts), sleep 1s every 50 posts and 250 ms between pages. HttpClient uses `RateLimitingHandler` and sends `Accept: text/css` (code comment: needed for "DDG issues" per kemono).
- Post list is cached to `<site>Cache.json` while parsing and deleted on success, so an interrupted rip resumes without refetching. A cache from a different update cursor is ignored.
- Collects per post: main file, attachments (filenames with `+` turned into spaces), links in the post body with file extensions (`.zip`, `.rar`, `.mp4`, ...), and external links.
- File server per path comes from the post response's attachment/video/preview `server` fields.
- External links for Google Drive, Mega and Dropbox are delegated to their parsers (`CreateParser`), each resolved once (Drive keyed by file id). Other external links are saved via `ExternalLinkExtractor.SaveExternalLinks`. `puu.sh` links are dropped.
- Attachments named `*download*.txt` are downloaded and any `https://mega.nz/` lines inside are added as links.
- `DotPartyLinkFixer` rejoins mega.nz links that the site's HTML split at `#`.
- Native files are deduplicated by filename and keyed by URL path (server subdomain can change between rips).
- Updatable (`IUpdatableHtmlParser`): default `NewItemsOnly` stops at the newest post of the previous rip; `FullDiff` refetches all. New items placed at the end.
- Settings (`DotPartySettings`, `ICustomSettingsHtmlParser`): per-creator filename scheme override, matched by service + user id.
- Has an unused second `CheckForSpecialCase` overload.

## KemonoParser

**Parser:** `KemonoParser` (`ParserName`: `kemono`)
**Sites:** https://kemono.party/, https://kemono.su/, https://kemono.cr/

### Quirks

- File URL: `<server or domain>/data<path>`. Empty referer (`IRefererOverrideHtmlParser`).
- `KemonoBadSubdomainErrorHandler`: on a 403 for a kemono (non-`.psd`) URL, throws `BadSubdomainException` so the download is retried on another subdomain.
- `KemonoCoomerLinkRule`: for `kemono.su/` or `coomer.su/` URLs with `?f=`, uses the `f` value as filename (or the last path segment if it contains `http`). Only matches the `.su` domains.

## CoomerParser

**Parser:** `CoomerParser` (`ParserName`: `coomer`)
**Sites:** https://coomer.party/, https://coomer.su/, https://coomer.st/

### Quirks

- Same as Kemono: `<server or domain>/data<path>`, empty referer, cache `coomerCache.json`.

## PawchiveParser

**Parser:** `PawchiveParser` (`ParserName`: `pawchive`)
**Sites:** https://pawchive.pw/, https://file.pawchive.pw/

### Quirks

- Post endpoint returns the post object directly (wrapped into a response with no attachments/server map).
- File URL: `https://file.pawchive.pw/data<path>`, or `https://img.pawchive.pw/thumbnail/data<path>` when the post's `HasFull` is false. Empty referer.
- `PawchiveRateLimitRule`: 1 request/second to `pawchive.pw` and `file.pawchive.pw`.
- `PawchiveUserAgentRule`: User-Agent `NicheImageRipper` for those domains.

## Helpers

- `Models/`: API DTOs and the cache model.
- `DotPartyExternalLinkExtractor`: finds external-site URLs in plain post text; filename `+` handling.
