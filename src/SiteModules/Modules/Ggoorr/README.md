# Ggoorr

**Parser:** `GgoorrParser` (`ParserName`: `ggoorr`)
**Sites:** https://ggoorr.net/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Article/post pages

## Quirks

- Dir name is `[ggoorr]<h1 link text> (<id>)`, where `<id>` is URL path segment 4 (`Split("/")[4]`).
- Collects `<img>` and `<video>` from the first `<div>` under `//div[@id='article_1']`; videos without a `src` fall back to their `<source>` child.
- Relative links are prefixed with the hardcoded CDN `https://cdn.ggoorr.net`.
