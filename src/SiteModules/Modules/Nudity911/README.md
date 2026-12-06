# Nudity911

**Parser:** `Nudity911Parser` (`ParserName`: `nudity911`)
**Sites:** https://www.nudity911.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery page

## Quirks

- Subclasses `Generic/GenericBabesGalleryParser`. Title comes from the first `//h1`, and images from `<img>` in a hardcoded table layout (`table[@width='650']//td[@width='33%']`).
- Full-size URLs are made by removing `tn_` from the thumbnail `src` and prefixing `https:`.
