# JoyMiiHub

**Parser:** `JoyMiiHubParser` (`ParserName`: `joymiihub`)
**Sites:** https://www.joymiihub.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery page

## Quirks

- Subclasses `Generic/HeaderTitleListGalleryParser` with no overrides: title from `header#top h1`, images are link `href`s in the `ul.list-gallery.static.css` list.
