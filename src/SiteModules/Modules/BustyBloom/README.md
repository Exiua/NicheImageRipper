# BustyBloom

**Parser:** `BustyBloomParser` (`ParserName`: `bustybloom`)
**Sites:** https://www.bustybloom.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery page

## Quirks

- No site-specific code; entirely inherits `ClickToEnlargeGalleryParser` (`../Generic`).
- Dir name is the `alt` of the "Click To Enlarge!" image, truncated at the first ` - `.
- Full-size URLs derived from `div.gallery_thumb` thumbnails by removing `tn_` and prefixing `https:`.
