# PrivateHomeClips

**Parser:** `PrivateHomeClipsParser` (`ParserName`: `privatehomeclips`)
**Sites:** https://privatehomeclips.com/
**Fetch method:** Browser (Selenium), with network capture used when the video is a blob.
**Supported pages:** Video page

## Quirks

- If `<video src>` is a `blob:`, waits for a captured `.m3u8` (`PrivateHomeClipsVideoCapturer`) and downloads it with `LinkInfo.M3U8YtDlp`, using the page as Referer.
- Filename is taken from the playlist URL: for `.mp4.m3u8` it is the last segment without `.m3u8`, otherwise the second-to-last segment.
- Otherwise uses `https://privatehomeclips.com` + the relative `src` directly.
