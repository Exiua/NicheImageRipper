# MainBabes

**Parser:** `MainBabesParser` (`ParserName`: `mainbabes`)
**Sites:** https://www.mainbabes.com/
**Fetch method:** Browser (Selenium) page scrape.
**Supported pages:** Gallery.

## Quirks

- Subclasses `Generic/GenericBabesGalleryParser`: dir name from `div.heading h2.title`, images from `<img>` in `div.thumbs_box div.thumb_box`, with the `tn_` thumbnail prefix stripped to get full size.
