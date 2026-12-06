# DecorativeModels

**Parser:** `DecorativeModelsParser` (`ParserName`: `decorativemodels`)
**Sites:** https://www.decorativemodels.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery page

## Quirks

- Thin subclass of `Generic/GenericBabesGalleryParser`: dir name from `h1.center`, images from `<img>` in `div.list.gallery`.
- Full-size URLs are derived by stripping the `tn_` thumbnail prefix and prepending the protocol.
