# PBabes

**Parser:** `PBabesParser` (`ParserName`: `pbabes`)
**Sites:** https://www.pbabes.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery page

## Quirks

- Subclasses `Generic/GenericBabesGalleryParser`. Title comes from the second `div.box_654`'s `h1`, and images from `<img>` under `//div[@style='margin-left:35px;']//a[@rel='nofollow']`.
- Full-size URLs are made by removing `tn_` from the thumbnail `src` and prefixing `https:`.
