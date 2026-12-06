# RossoPorn

**Parser:** `RossoPornParser` (`ParserName`: `rossoporn`)
**Sites:** https://www.rossoporn.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery pages

## Quirks

- Subclasses `Generic/GenericBabesGalleryParser`; only supplies XPaths (title `//div[@class='content_right']//h1`, images under `//div[@class='wrapper_g']`).
- Full-size URLs are derived by stripping the `tn_` thumbnail prefix from each `<img>` src.
