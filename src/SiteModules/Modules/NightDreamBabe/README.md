# NightDreamBabe

**Parser:** `NightDreamBabeParser` (`ParserName`: `nightdreambabe`)
**Sites:** https://www.nightdreambabe.com/
**Fetch method:** Browser (Selenium) page scrape.
**Supported pages:** Gallery.

## Quirks

- Subclasses `Generic/GenericBabesGalleryParser`: dir name from `section.outer-section h2.section-title.title`, images from `<img>` inside `a.gallery-card` in the `lightgallery` thumbs container, with the `tn_` thumbnail prefix stripped to get full size.
