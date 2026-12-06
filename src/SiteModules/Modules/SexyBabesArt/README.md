# SexyBabesArt

**Parser:** `SexyBabesArtParser` (`ParserName`: `sexybabesart`)
**Sites:** https://www.sexybabesart.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery pages

## Quirks

- Subclasses `Generic/GenericBabesGalleryParser`; only supplies XPaths (title `//div[@class='content-title']/h1`, images under `//div[@class='thumbs']`).
- Full-size URLs are derived by stripping the `tn_` thumbnail prefix from each `<img>` src.
