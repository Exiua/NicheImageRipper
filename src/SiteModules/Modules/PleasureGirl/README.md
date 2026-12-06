# PleasureGirl

**Parser:** `PleasureGirlParser` (`ParserName`: `pleasuregirl`)
**Sites:** https://www.pleasuregirl.net/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery page

## Quirks

- Subclasses `Generic/GenericBabesGalleryParser`. Title comes from `h2.title`, and images from `<img>` under `div.lightgallery-wrap div.grid-item.thumb`.
- Full-size URLs are made by removing `tn_` from the thumbnail `src` and prefixing `https:`.
