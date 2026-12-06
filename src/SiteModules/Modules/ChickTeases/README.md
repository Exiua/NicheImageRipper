# ChickTeases

**Parser:** `ChickTeasesParser` (`ParserName`: `chickteases`)
**Sites:** https://www.chickteases.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery page

## Quirks

- Thin subclass of `Generic/GenericBabesGalleryParser`: dir name from `h1#galleryModelName`, images from `<img>` in `div.minithumbs`.
- Full-size URLs are derived by stripping the `tn_` thumbnail prefix and prepending the protocol.
