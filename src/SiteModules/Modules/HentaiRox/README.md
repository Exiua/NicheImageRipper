# HentaiRox

**Parser:** `HentaiRoxParser` (`ParserName`: `hentairox`)
**Sites:** https://hentairox.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery page

## Quirks

- Uses `Generate` mode: base URL is the first `#append_thumbs img.lazy.preloader` `data-src`, count from the first word of `li.pages`.
