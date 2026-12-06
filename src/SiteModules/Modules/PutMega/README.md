# PutMega

**Parser:** `PutMegaParser` (`ParserName`: `putmega`)
**Sites:** https://putmega.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Album page

## Quirks

- Follows `li.pagination-next` links (`&amp;` unescaped, 250 ms delay) until none remain.
- Full-size URLs are made by removing `.md` from the thumbnail `src`.
