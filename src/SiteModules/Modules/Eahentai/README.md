# Eahentai

**Parser:** `EahentaiParser` (`ParserName`: `eahentai`)
**Sites:** https://eahentai.com/
**Fetch method:** Browser (Selenium) page scrape with lazy loading
**Supported pages:** Gallery page (`div.gallery`)

## Quirks

- 1s delay plus default lazy-load scroll before scraping.
- Dir name is the first `<h2>`.
- Thumbnail -> full size: removes `/thumbnail` and replaces `t.` with `.` in the src.
