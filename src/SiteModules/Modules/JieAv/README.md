# JieAv

**Parser:** `JieAvParser` (`ParserName`: `jieav`)
**Sites:** https://www.jieav.com/
**Fetch method:** Browser (Selenium) page scrape + network capture of the HLS playlist
**Supported pages:** Video page

## Quirks

- Starts a network capture (`JieAvCapturer`), refreshes the page, and polls every 250ms until an `index.m3u8` response is seen; the first one is the only file returned.
- The polling loop has no timeout; it only ends on a captured playlist or cancellation.
- `JieAvCapturer.cs` - `PlaylistCapturer` matching `index.m3u8` responses, id = second-to-last URL segment.
