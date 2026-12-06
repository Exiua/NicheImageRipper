# Xiuren

**Parser:** `XiurenParser` (`ParserName`: `xiuren`)
**Sites:** https://xiuren.biz/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Post/gallery page

## Quirks

- Dir name from `h1.jeg_post_title`.
- Images are all `<a>` hrefs inside `div.content-inner ` (class has a trailing space, matching site markup); no filtering of non-image links.
