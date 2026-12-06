# Av19a

**Parser:** `Av19aParser` (`ParserName`: `av19a`)
**Sites:** https://av19a.com/
**Fetch method:** FlareSolverr (`SolveParseAddCookies`) page scrape; HLS download via ffmpeg
**Supported pages:** Single video page

## Quirks

- Extracts `vvv=` (playlist path) and `t=` (filename) from the `#player` iframe `src` and builds the playlist URL on a hardcoded host `https://z124fdsf6dsf.onymyway.top/`.
- Downloaded as M3U8 via ffmpeg, saved as `<t>.mp4`, with hardcoded referer `https://david.cdnbuzz.buzz/`.
- Base class for `Avav19Parser`.
