# XArtHunter

**Parser:** `XArtHunterParser` (`ParserName`: `xarthunter`)
**Sites:** https://www.xarthunter.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery page

## Quirks

- Subclasses `Generic/HeaderTitleListGalleryParser` with no overrides: title from `header#top h1`, images are the `<a>` hrefs in the `ul.list-gallery.static.css` list.
