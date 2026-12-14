# Pornhub

**Parser:** `PornhubParser` (`ParserName`: `pornhub`)
**Sites:** https://www.pornhub.com/
**Fetch method:** Browser (Selenium) page scrape. Video URLs are read from the player's embedded JSON config.
**Supported pages:** Video `view_video.php?viewkey=`, album `/album/`, photo `/photo/`, gif `/gif/`, model `/model/` and pornstar `/pornstar/` pages. Anything else throws.

## Quirks

- Requires a cookie in the site config, set as `il`. It also sets `accessAgeDisclaimerPH=1` and `adBlockAlertHidden=1`.
- Implements `INormalizingHtmlParser`: video URLs are normalized to `view_video.php?viewkey=<id>`, and other URLs are cut to their first 5 path segments with the query removed.
- `TimeSensitiveHtmlParser`: links expire. The post list is cached (`TimeSensitiveParserStateManager`) and refreshed in batches of 25 via `UpdateLink`. `PornhubExpiredLinkHandler` turns 404/410 download errors into `UrlExpiredException` to trigger a refresh.
- Model/pornstar: collects `/photos/public`, `/gifs/video`, `/videos` (paginated) and drops channel/model/pornstar links. Album posts are expanded to individual photo links in the cache.
- Video: picks the highest single-quality `mediaDefinitions` entry (adaptive HLS entries are skipped), tagged `LinkInfo.ObfuscatedM3U8`, named `<title>.mp4`, Referer `https://pornhub.com/`.
- Per-post retries: element-not-found retries with no cap; 60 s WebDriver timeouts regenerate the driver; other WebDriver errors get 4 attempts. Sleeps 5 s every 50 posts.
- `PhncdnLinkRule` (`phncdn`): filename from path segment 8 (or the last segment), with `.m3u8` URLs tagged `ObfuscatedM3U8`.
- Updatable (`IUpdatableHtmlParser`): default `NewItemsOnly` skips loading posts (and album photos) ripped before, and stops paging the most recent videos at a page that was all ripped before; `FullDiff` loads them all again. Item keys are `video:<viewkey>`, `photo:<id>` and `gif:<id>`, since file links are signed and expire. Model/pornstar pages list newest first, so new items are placed at the start (at the end for albums). The post list is always fetched again rather than read from the cache, and the cache only stores the posts of links actually downloaded, so `UpdateLinks` stays aligned with an update's downloads.
