# Deviantart

**Parser:** `DeviantartParser` (`ParserName`: `deviantart`)
**Sites:** https://www.deviantart.com/
**Fetch method:** Browser (Selenium) page load only; actual download delegated to the external tool `gallery-dl`
**Supported pages:** Any URL; dir name is the first path segment (the username)

## Quirks

- `Parse` does no scraping (TODO in code); it returns `RipInfo.ForExternalTool` with the page URL.
- `DeviantArtExternalToolDownloadStrategy` (applies to site `deviantart`) runs `gallery-dl -D <dir> <url>`, logging to `Logs/gallery-dl.log`. Requires `gallery-dl` on PATH.
- Login required: credentials from the `deviantart` site config. They are passed to gallery-dl via a temporary JSON config file (deleted afterwards) rather than on the command line. Missing credentials throw.
- On failure, the last line of gallery-dl's stderr is reported.
- `DeviantartParser` does not implement `IHtmlParser`, so `HtmlParserFactory` (which requires it) will not discover/register this parser.
