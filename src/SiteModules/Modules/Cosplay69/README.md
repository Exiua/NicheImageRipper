# Cosplay69

**Parser:** `Cosplay69Parser` (`ParserName`: `cosplay69`)
**Sites:** https://cosplay69.net/
**Fetch method:** Browser (Selenium) page scrape with lazy-load scrolling; network capture for video posts
**Supported pages:** Image post or video post

## Quirks

- If the page has any `<iframe>`, it is treated as a video post: network capture is set up with `Cosplay69VideoCapturer`, the page is refreshed, and the captured `master.m3u8` playlist URLs become the only links (images are ignored).
- The capture loop retries every second with no timeout.
- Otherwise images come from `<img>` in `div.entry-content.gridnext-clearfix`.
- `Cosplay69VideoCapturer.cs`: matches responses whose URL contains `master.m3u8`, keyed by the `f=` query param.
