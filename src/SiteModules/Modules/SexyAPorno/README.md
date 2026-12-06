# SexyAPorno

**Parser:** `SexyAPornoParser` (`ParserName`: `sexyaporno`)
**Sites:** https://www.sexyaporno.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery pages

## Quirks

- Subclasses `Generic/ClickToEnlargeGalleryParser` with no overrides.
- Dir name is the `alt` text of `img[@title='Click To Enlarge!']`, cut at the first ` - `.
- Images come from `div.gallery_thumb` thumbnails with the `tn_` prefix stripped.
