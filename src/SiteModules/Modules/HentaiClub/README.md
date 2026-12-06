# HentaiClub

**Parser:** `HentaiClubParser` (`ParserName`: `hentaiclub`)
**Sites:** https://www.hentaiclub.net/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Post/gallery page

## Quirks

- Lazy loads the page (scroll-by, 1250px increments) before parsing.
- Dir name taken from `span.post-info-text`; images are the `<img>` in each child `div` of `#masonry`.
