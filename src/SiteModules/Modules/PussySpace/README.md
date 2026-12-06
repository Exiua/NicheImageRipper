# PussySpace

**Parser:** `PussySpaceParser` (`ParserName`: `pussyspace`)
**Sites:** https://www.pussyspace.com/
**Fetch method:** Browser (Selenium) with network capture
**Supported pages:** Video page (ID is the part of the URL after the first `-`)

## Quirks

- `PussySpaceCapturer` captures `master.m3u8` (ID from the `_tid` query parameter). The first captured link is downloaded with `LinkInfo.M3U8YtDlp`.
- Directory name is the `<h1>` text nodes joined, followed by `(<id>)` with no space before it.
