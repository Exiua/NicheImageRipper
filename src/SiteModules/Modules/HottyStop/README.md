# HottyStop

**Parser:** `HottyStopParser` (`ParserName`: `hottystop`)
**Sites:** https://www.hottystop.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery page

## Quirks

- Dir name from the `h1` in the content block, falling back to a `u` element.
- Images are the `href`s of links in `ul.gallery`.
