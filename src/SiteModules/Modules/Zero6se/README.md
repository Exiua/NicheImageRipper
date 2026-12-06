# Zero6se

**Parser:** `Zero6SeParser` (`ParserName`: `06se`)
**Sites:** https://www.06se.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Article/gallery page

## Quirks

- Dir name from `h1.article-title a`.
- Images from `<img>` in `div.article-content`, preferring lazy-load `data-src` over `src`; empty srcs are skipped.
