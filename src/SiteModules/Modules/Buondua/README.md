# Buondua

**Parser:** `BuonduaParser` (`ParserName`: `buondua`)
**Sites:** https://buondua.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery/article page

## Quirks

- Each page is lazy-loaded (scroll-by) before scraping `div.article-fulltext` images.
- Pagination: page count = number of `<span>`s in `div.pagination-list`; pages loaded as `<url>?page=N` (a `?page=1` in the input URL is stripped first).
- Dir name: the trailing `(... pictures/photos)` count is dropped from the title.
