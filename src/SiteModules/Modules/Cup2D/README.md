# Cup2D

**Parser:** `Cup2DParser` (`ParserName`: `cup2d`)
**Sites:** https://cup2d.com/
**Fetch method:** Browser (Selenium) page scrape with lazy-load scrolling
**Supported pages:** Post page (`div.entry-content.gridshow-clearfix/div`)

## Quirks

- Collects direct child `<a>` hrefs (images) and `<iframe>` srcs (embeds), in page order.
- Iframe embed URLs are rewritten `/embed/` -> `/file/`.
