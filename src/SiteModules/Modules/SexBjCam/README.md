# SexBjCam

**Parser:** `SexBjCamParser` (`ParserName`: `sexbjcam`)
**Sites:** https://sexbjcam.com/
**Fetch method:** FlareSolverr (`SolveParseAddCookies`) for the post page, then browser network capture of the embedded player's HLS playlist
**Supported pages:** Video post pages

## Quirks

- Cloudflare bypass with session regeneration on failure.
- Navigates the browser to the `<iframe allowfullscreen>` player and captures the first `master.m3u8` response (`SexBjCamVideoCapturer`).
- Output is a single `playlist.m3u8` link downloaded via ffmpeg (`LinkInfo.M3U8Ffmpeg`), with the iframe's origin as referer.
- The capture loop busy-waits with no delay or timeout until a playlist is seen.
