# MetArtHunter

**Parser:** `MetArtHunterParser` (`ParserName`: `metarthunter`)
**Sites:** https://www.metarthunter.com/
**Fetch method:** Browser (Selenium) page scrape.
**Supported pages:** Gallery.

## Quirks

- Subclasses `Generic/HeaderTitleListGalleryParser`: dir name from `header#top h1`, image links are `<a>` hrefs in the `ul.list-gallery.static.css` list.
