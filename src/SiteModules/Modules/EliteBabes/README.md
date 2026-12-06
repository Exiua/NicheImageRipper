# EliteBabes

**Parser:** `EliteBabesParser` (`ParserName`: `elitebabes`)
**Sites:** https://www.elitebabes.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery page

## Quirks

- Thin subclass of `Generic/ListGalleryStaticParser`: links are the anchor `href`s in `ul.list-gallery.static.css.has-data`.
- Dir name is the `alt` text of the first image.
