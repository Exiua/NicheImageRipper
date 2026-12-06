# GrabPussy

**Parser:** `GrabPussyParser` (`ParserName`: `grabpussy`)
**Sites:** https://www.grabpussy.com/
**Fetch method:** Browser (Selenium) page scrape, via the shared `GenericBabesGalleryParser` base
**Supported pages:** Gallery pages

## Quirks

- All parsing logic lives in `Generic/GenericBabesGalleryParser`; this class only supplies XPaths.
- Dir name: `<h1>` in the second `//div[@class='c-title']`. Images: `<img>` inside `//div[@class='gal own-gallery-images']/a`.
- Full-size URLs are derived by stripping the `tn_` thumbnail prefix from each `src`.
