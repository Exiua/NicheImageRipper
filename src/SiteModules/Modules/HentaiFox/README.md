# HentaiFox

**Parser:** `HentaiFoxParser` (`ParserName`: `hentaifox`)
**Sites:** https://hentaifox.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery page

## Quirks

- Uses `Generate` mode: the first `.g_thumb` image `src` is the base URL and the page count comes from the last word of `span.i_text.pages`; URLs are generated sequentially rather than scraped.
