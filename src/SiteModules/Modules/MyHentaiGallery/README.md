# MyHentaiGallery

**Parser:** `MyHentaiGalleryParser` (`ParserName`: `myhentaigallery`)
**Sites:** https://myhentaigallery.com/
**Fetch method:** Browser (Selenium) page scrape.
**Supported pages:** Gallery.

## Quirks

- Dir name from `div.comic-description h1`.
- Thumbnail URLs from `ul.comics-grid` are rewritten `/thumbnail/` -> `/original/` for full size.
