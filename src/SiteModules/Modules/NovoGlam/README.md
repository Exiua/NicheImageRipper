# NovoGlam

**Parser:** `NovoGlamParser` (`ParserName`: `novoglam`)
**Sites:** https://www.novoglam.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery page

## Quirks

- Subclasses `Generic/GenericBabesGalleryParser`. Title comes from `//div[@id='heading']//h1`, and images from `<img>` under `//ul[@id='myGalleryThumbs']`.
- Full-size URLs are made by removing `tn_` from the thumbnail `src` and prefixing `https:`.
