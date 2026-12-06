# TubeAsianCams

**Parser:** `TubeAsianCamsParser` (`ParserName`: `tubeasiancams`)
**Sites:** https://tubeasiancams.com/
**Fetch method:** Browser (Selenium) + network capture of HLS playlist
**Supported pages:** Video post page

## Quirks

- Switches into the embedded player iframe and clicks `div#a` to start playback; `TubeAsianCamVideoCapturer` captures `master.m3u8` responses.
- If the captured URL carries the real playlist in an encoded `mu=` query param, it is extracted and unescaped.
- Output is an M3U8 (ffmpeg) download named `<t param>.mp4`, with hardcoded referer `https://jilliandescribecompany.com/`.
- The capture loop busy-waits with no delay or timeout until a playlist appears.
