# BabesBang

**Parser:** `BabesBangParser` (`ParserName`: `babesbang`)
**Sites:** https://www.babesbang.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery page

## Quirks

- Thin subclass of `GenericBabesGalleryParser` (`../Generic`); only supplies the title XPath (`div.main-title`) and image container XPath (`div.gal-block`).
- Full-size URLs derived from thumbnails by removing `tn_` and prefixing `https:`.
