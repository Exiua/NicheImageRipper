# MissAv

**Parser:** `MissAvParser` (`ParserName`: `missav`)
**Sites:** https://missav.ws/
**Fetch method:** Browser (Selenium) + network capture of the HLS playlist (`MissAvVideoCapturer`).
**Supported pages:** Video page.

## Quirks

- Refreshes the page after enabling capture, then waits for a `playlist.m3u8` response.
- Downloaded with yt-dlp (`LinkInfo.M3U8YtDlp`), referer = page URL; filename = 4th playlist URL segment + `.mp4`.
- Dir name from the first `h1` with a class attribute.
- `/genres/` URLs throw `FeatureNotSupportedException` (checked after the page is loaded).
