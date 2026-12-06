# HentaiHand

**Parser:** `HentaiHandParser` (`ParserName`: `hentaihand`)
**Sites:** https://hentaihand.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Comic/gallery page

## Quirks

- Waits for the gallery thumbnail XPath and lazy loads (scroll-by) before parsing.
- Uses `Generate` mode: first thumbnail `src` with `/thumbnails/` -> `/images/` as the base URL; page count parsed from the parenthesised number in `h6.box-header`.
