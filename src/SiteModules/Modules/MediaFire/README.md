# MediaFire

**Parser:** `MediaFireParser` (`ParserName`: `mediafire`)
**Sites:** https://www.mediafire.com/
**Fetch method:** Browser (Selenium) page scrape.
**Supported pages:** Single file (`/file/`).

## Quirks

- Derives from `ParameterizedHtmlParser`, so other parsers can delegate MediaFire links to it.
- Dir name is the file name (`div.filename`); link is the `a#downloadButton` href.
- Any non-`/file/` URL (e.g. folders) throws `NotImplementedException`.
