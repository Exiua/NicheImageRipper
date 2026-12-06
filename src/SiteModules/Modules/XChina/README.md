# XChina

**Parser:** `XChinaParser` (`ParserName`: `xchina`)
**Sites:** https://en.xchina.co/
**Fetch method:** Browser (Selenium) page scrape + DOM interaction
**Supported pages:** Video `/video/...`, photo set (any other page)

## Quirks

- Dir name is `[<publisher>] <id> - <title>`; publisher from the video-camera or user icon row, id from the series row or the `id-<id>.` part of the URL.
- Video URL: `<video>` src, or for `blob:` srcs, the URL passed to `hls.loadSource("...")` in the player's inline script.
- Photo sets: first collects embedded videos (count from the `controls` index, clicking the next button `div[go='1']` and re-parsing until the src changes), then photos.
- Photo thumbnails are converted to full size by cutting the src at the first `_` and appending `.jpg`.
- Photo pages paginate via `a.next` (hardcoded `https://en.xchina.co` prefix).
