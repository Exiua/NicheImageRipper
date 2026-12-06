# Three600000

**Parser:** `Three600000Parser` (`ParserName`: `3600000`)
**Sites:** https://3600000.xyz/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Post/gallery page

## Quirks

- Dir name from `h1.entry-title`.
- Images are the `href`s of `<a>` tags in the first `<p>` of `div.entry-content` (links to full-size images, not `<img>` srcs).
