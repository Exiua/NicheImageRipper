# EightMuses

**Parser:** `EightMusesParser` (`ParserName`: `8muses`)
**Sites:** https://comics.8muses.com/
**Fetch method:** Browser (Selenium) page scrape with lazy loading
**Supported pages:** Comic/album page (`div.gallery`)

## Quirks

- Waits for `div.gallery`, then lazy loads.
- Dir name is the last breadcrumb link.
- Thumbnail -> full size: `/th/` -> `/fm/`, with `https://comics.8muses.com` prepended.
- No pagination handling; only images on the loaded page are collected.
