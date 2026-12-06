# JRants

**Parser:** `JRantsParser` (`ParserName`: `jrants`)
**Sites:** https://en.jrants.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Post (multi-page)

## Quirks

- Lazy loads each page (scroll-by, 1250px increments).
- Follows the "Next" link in `div.pgntn-page-pagination-block` across pages.
- Throws `RipperException` if a page with no images still has a next page (only the last page may be empty).
