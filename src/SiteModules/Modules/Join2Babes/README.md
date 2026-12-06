# Join2Babes

**Parser:** `Join2BabesParser` (`ParserName`: `join2babes`)
**Sites:** https://www.join2babes.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery page

## Quirks

- Subclasses `Generic/GenericBabesGalleryParser`; only supplies XPaths (title `div.gallery_title_div h1`, images in `div.gthumbs`).
- Full-size URLs come from the base class: protocol prefixed and `tn_` removed from thumbnail `src`.
