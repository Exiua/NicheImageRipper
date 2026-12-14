# Pixiv

**Parser:** `PixivParser` (`ParserName`: `pixiv`)
**Sites:** https://www.pixiv.net/
**Fetch method:** JSON API via the in-repo `PixivApi` library (refresh-token auth). Ugoira metadata is fetched in the browser at download time.
**Supported pages:** Artist/user page (artist ID is taken from URL path segment 5, e.g. `/en/users/<id>`)

## Quirks

- Needs both a `PHPSESSID` cookie (`Cookies`) and a refresh token (`Key`) in the site config. Without either, it returns an empty rip.
- Pages through user illusts 30 at a time, with a 500 ms delay. Directory name is `[Pixiv] <name> (<id>)`.
- Multi-page illusts use `ToOriginalUrl()` on the large URLs. Unsupported illust types are logged and skipped.
- External links in illust captions are extracted (`/jump.php?` unwrapped) and added if another parser can handle them.
- Ugoira: tagged `pixiv-ugoira` and saved as `<id>.webp`. `PixivUgoiraDownloadStrategy` loads `ajax/illust/<id>/ugoira_meta` in the browser with a rotated session cookie (`TokenManager`, 24 h). It then downloads the frame zip (`originalSrc`, falling back to `src`) with an artwork Referer and assembles an animation with ImageMagick.
- `PixivExtensionFallbackErrorHandler`: on 404 it retries `.jpg` as `.png`, then `.gif`, then skips (not counted as a failure).
- Updatable (`IUpdatableHtmlParser`): default `NewItemsOnly` stops paging after a page whose illusts were all ripped before; `FullDiff` lists every illust. Item keys are `illust:<id>/<page>` for original images (their URL holds the upload time, which changes on edit); ugoira and caption links are keyed by URL. Illusts are listed newest first, so new items are placed at the start.
