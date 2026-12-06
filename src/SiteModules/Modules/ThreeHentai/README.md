# ThreeHentai

**Parser:** `ThreeHentaiParser` (`ParserName`: `3hentai`)
**Sites:** https://3hentai.net/
**Fetch method:** Browser (Selenium) page scrape with lazy loading
**Supported pages:** Gallery page

## Quirks

- Lazy-loads the page (scroll-by, 1250px increments) before parsing.
- Full-size URLs derived from thumbnails in `#thumbnail-gallery` by replacing `t.` with `.` in the src (e.g. `1t.jpg` -> `1.jpg`).
