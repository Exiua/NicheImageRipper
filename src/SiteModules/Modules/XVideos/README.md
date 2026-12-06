# XVideos

**Parser:** `XVideosParser` (`ParserName`: `xvideos`)
**Sites:** https://www.xvideos.com/
**Fetch method:** Browser (Selenium) + network capture of HLS playlist
**Supported pages:** Video page `/video.<id>/...`

## Quirks

- Sets up `XVideosCapturer` (matches `hls.m3u8` responses), refreshes the page, and waits for the playlist via `WaitForPlaylist`.
- Output is an M3U8 (ffmpeg) download named `<penultimate playlist path segment>.mp4`, with the video page as referer.
- Dir name is the first text node of `h2.page-title` plus ` (<id>)`, where id is taken from the `video.<id>` path segment.
