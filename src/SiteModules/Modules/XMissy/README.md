# XMissy

**Parser:** `XMissyParser` (`ParserName`: `xmissy`)
**Sites:** https://xmissy.nl/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery page

## Quirks

- Clicks the `#loadallbutton` "load all" button if present, then waits 1 s before parsing.
- Dir name from `h1#pagetitle`; images are `<img>` srcs inside `div.noclick-image` within `#gallery`.
