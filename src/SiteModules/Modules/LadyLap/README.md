# LadyLap

**Parser:** `LadyLapParser` (`ParserName`: `ladylap`)
**Sites:** https://www.ladylap.com/
**Fetch method:** Browser (Selenium) page scrape.
**Supported pages:** Paginated listing page (`<url>/<n>`).

## Quirks

- Dir name is the first `<strong>` on the page.
- Page count = number of `<li>` in `ul.pagination`; pages fetched as `<url>/<n>` with a 1 s delay.
- Collects `<a>` hrefs from the third `div.col-md-12.col-lg-12` (prefixed with `https://www.ladylap.com`); these are links, not direct image URLs.
- Always fetches one extra page past the last one.
- Copies the browser's cookies into the request `Cookie` header for downloads.
