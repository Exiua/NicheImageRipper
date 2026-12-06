# SexyNakeds

**Parser:** `SexyNakedsParser` (`ParserName`: `sexynakeds`)
**Sites:** https://www.sexynakeds.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery pages

## Quirks

- Subclasses `Generic/GenericBabesGalleryParser`; only supplies XPaths (title is the second `div.box h1`, images under `//div[@class='post_tn']`).
- Full-size URLs are derived by stripping the `tn_` thumbnail prefix from each `<img>` src.
