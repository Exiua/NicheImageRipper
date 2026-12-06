# PMateHunter

**Parser:** `PMateHunterParser` (`ParserName`: `pmatehunter`)
**Sites:** https://pmatehunter.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery page

## Quirks

- Subclasses `Generic/HeaderTitleListGalleryParser`. Title comes from `//header[@id='top']//h1`, and images are the `<a href>` values in the `ul.list-gallery.static.css` list.
