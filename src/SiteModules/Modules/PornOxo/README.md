# PornOxo

**Parser:** `PornOxoParser` (`ParserName`: `pornoxo`)
**Sites:** https://www.pornoxo.com/
**Fetch method:** Browser (Selenium) with network capture
**Supported pages:** Video page (ID taken from URL path segment 4)

## Quirks

- `PornOxoCapturer` matches `index.m3u8` or `.mp4` on `cdn.pornoxo.com`. The first captured link is downloaded with `LinkInfo.M3U8Ffmpeg`.
- Directory name is the first text node of `div.video-top-header h1` plus ` (<id>)`.
