# BabesInPorn

**Parser:** `BabesInPornParser` (`ParserName`: `babesinporn`)
**Sites:** https://www.babesinporn.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery page

## Quirks

- Thin subclass of `GenericBabesGalleryParser` (`../Generic`); only supplies the title XPath (`h1.blockheader`) and image container XPath (`div.list.gallery`).
- Full-size URLs derived from thumbnails by removing `tn_` and prefixing `https:`.
