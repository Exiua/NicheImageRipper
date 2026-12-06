# BabesAround

**Parser:** `BabesAroundParser` (`ParserName`: `babesaround`)
**Sites:** https://www.babesaround.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery page

## Quirks

- Thin subclass of `GenericBabesGalleryParser` (`../Generic`); only supplies the title XPath (`section.outer-section h2`) and image container XPath (`div.lightgallery`).
- Full-size URLs derived from thumbnails by removing `tn_` and prefixing `https:`.
