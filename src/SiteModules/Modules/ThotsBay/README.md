# ThotsBay

**Parser:** `ThotsBayParser` (no `ParserName`/`SupportedUrls`)
**Sites:** thotsbay.tv (from source comments/hardcoded URLs only)
**Fetch method:** Browser (Selenium) page scrape with lazy loading
**Supported pages:** Actor pages (dir name from `div.actor-name h1`)

## Quirks

- Non-functional: does not implement `IHtmlParser`, so it is not registered, and `Parse` always returns an empty file list.
- It visits every media item page but extracts nothing; a source comment says videos are blob URLs and the parser is on hold.
