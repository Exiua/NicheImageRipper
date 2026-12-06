# EroMe

**Parser:** `EroMeParser` (`ParserName`: `erome`)
**Sites:** https://www.erome.com/
**Fetch method:** Browser (Selenium) page scrape with lazy-load scrolling
**Supported pages:** Album page

## Quirks

- Dir name is the first `<h1>`.
- Media comes from the second `div.col-sm-12.page-content`; each child takes its `<img>` src, or the `<video><source>` src if there is no image.
