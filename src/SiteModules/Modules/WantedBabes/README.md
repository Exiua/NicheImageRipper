# WantedBabes

**Parser:** `WantedBabesParser` (`ParserName`: `wantedbabes`)
**Sites:** https://www.wantedbabes.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery page

## Quirks

- Subclasses `Generic/GenericBabesGalleryParser`; only overrides the XPaths (title `#main-content h1`, images in `div.gallery`).
- Full-size URLs come from stripping the `tn_` thumbnail prefix from img srcs (base class behavior).
