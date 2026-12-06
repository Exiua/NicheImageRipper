# LiveJasminBabes

**Parser:** `LiveJasminBabesParser` (`ParserName`: `livejasminbabes`)
**Sites:** https://www.livejasminbabes.net/
**Fetch method:** Browser (Selenium) page scrape.
**Supported pages:** Gallery.

## Quirks

- Subclasses `Generic/GenericBabesGalleryParser`: dir name from `div#gallery_header h1`, images from `<img>` in `div.gallery_thumb`, with the `tn_` thumbnail prefix stripped to get full size.
