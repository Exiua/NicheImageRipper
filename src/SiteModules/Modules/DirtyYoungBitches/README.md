# DirtyYoungBitches

**Parser:** `DirtyYoungBitchesParser` (`ParserName`: `dirtyyoungbitches`)
**Sites:** https://www.dirtyyoungbitches.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery page

## Quirks

- Thin subclass of `Generic/GenericBabesGalleryParser`: dir name from `div.title-holder h1`, images from `<img>` in `div.container.cont-light div.images a.thumb`.
- Full-size URLs are derived by stripping the `tn_` thumbnail prefix and prepending the protocol.
