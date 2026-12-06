# NovoHot

**Parser:** `NovoHotParser` (`ParserName`: `novohot`)
**Sites:** https://www.novohot.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery page

## Quirks

- Subclasses `Generic/GenericBabesGalleryParser`. Title comes from `//div[@id='viewIMG']//h1`, and images from `<img>` under `//div[@class='runout']/a`.
- Full-size URLs are made by removing `tn_` from the thumbnail `src` and prefixing `https:`.
