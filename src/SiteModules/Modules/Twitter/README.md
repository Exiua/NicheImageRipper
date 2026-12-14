# Twitter

**Parser:** `TwitterParser` (`ParserName`: `twitter`, additional name `x` via `IMultiSiteHtmlParser`)
**Sites:** https://x.com/
**Fetch method:** Browser (Selenium) page scrape + network capture of HLS playlists
**Supported pages:** User profile (always rewritten to the `/media` tab)

## Quirks

- Requires an `auth_token` cookie in the `twitter` site config `Cookies`; throws `MissingCookieException` otherwise. The cookie is injected into the browser.
- Dir name is the username (first path segment). Non-`/media` URLs are redirected to `https://twitter.com/<user>/media` (twitter.com, not x.com).
- Scrolls the media grid until no new post links appear, then visits each post individually.
- Images are upgraded to `&name=4096x4096`; emoji images are skipped. Videos are captured by `TwitterVideoCapturer` (`.m3u8` responses); GIFs come from `<video>` src.
- Per-post retries (4) with exponential backoff (2.5 s base, 60 s cap, jitter), plus a 5 min boost on the second-to-last attempt.
- Posts that still fail are retried once more after a 10 minute wait (cookies reset). Failures at that point go to the failed-URL log; recovered media is inserted back in original order.
- Updatable (`IUpdatableHtmlParser`): default `NewItemsOnly` skips visiting tweets already ripped and stops scrolling the media grid once a whole scroll's worth of newly loaded tweets were all ripped before; `FullDiff` scrolls and visits every tweet. Item keys are `post:<statusId>/<index>` (index = position in the tweet's media, videos first), so captured playlist URLs can change without making a new item. New items are placed at the start (the grid is newest first).
