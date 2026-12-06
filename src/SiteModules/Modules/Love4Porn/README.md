# Love4Porn

**Parser:** `Love4PornParser` (no `ParserName`/`SupportedUrls`; does not implement `IHtmlParser`)
**Sites:** love4porn.com (per doc comment only; not registered)
**Fetch method:** Browser (Selenium) page scrape.
**Supported pages:** Video page.

## Quirks

- Not registered as a site parser, so it is effectively unused.
- Appends `asgtbndr=1&play=true` to the URL before loading (uses `?` if the URL ends in `/`, else `&`).
- Dir name = `<h1>` text plus ` (<id>)`, where id is the 5th URL segment.
- Downloads the first `<video>` src.
