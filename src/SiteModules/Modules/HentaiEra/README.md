# HentaiEra

**Parser:** `HentaiEraParser` (`ParserName`: `hentaiera`)
**Sites:** https://hentaiera.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery page

## Quirks

- Does not collect every image link: takes the first thumbnail's `data-src` and the page count from `#pages_btn`, then returns a `Generate`-mode RipInfo (URLs generated sequentially from the base URL).
- Thumbnail lookup depends on lazy-load classes (`lazy filtered entered loaded` or `lazy entered loaded`), so the images must already be loaded in the browser.
