# XHamster

**Parser:** `XHamsterParser` (`ParserName`: `xhamster`)
**Sites:** https://xhamster.com/
**Fetch method:** Browser (Selenium) + network capture of HLS playlist
**Supported pages:** Video page

## Quirks

- Sets up `XHamsterCapturer` (matches `_TPL_.h264.mp4.m3u8` responses), refreshes the page, and waits for the playlist via `WaitForPlaylist`.
- Output is an M3U8 (ffmpeg) download named after the first comma-separated value of the playlist's `key` query param, plus `.mp4`.
- Dir name is the `<h1>` text plus ` (<id>)`, where id is the last `-`-separated URL token (query stripped).
