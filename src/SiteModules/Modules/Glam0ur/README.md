# Glam0ur

**Parser:** `Glam0urParser` (`ParserName`: `glam0ur`)
**Sites:** https://www.glam0ur.com/
**Fetch method:** Browser (Selenium) page scrape, via the shared `GenericBabesGalleryParser` base
**Supported pages:** Gallery pages

## Quirks

- All parsing logic lives in `Generic/GenericBabesGalleryParser`; this class only supplies XPaths.
- Dir name: `//div[@class='picnav']//h1`. Images: `<img>` inside `//div[@class='center']/a`.
- Full-size URLs are derived by stripping the `tn_` thumbnail prefix from each `src`.
