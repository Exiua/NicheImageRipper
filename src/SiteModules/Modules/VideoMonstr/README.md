# VideoMonstr

**Parser:** `VideoMonstrParser` (`ParserName`: `videomonstr`)
**Sites:** https://videomonstr.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Video page

## Quirks

- Single file: the `<video>` src.
- Dir name is the `<h1>` text before ` – ` plus ` (<id>)`, where id is the second URL path segment.
