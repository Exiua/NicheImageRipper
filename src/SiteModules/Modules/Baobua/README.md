# Baobua

**Parser:** `BaobuaParser` (`ParserName`: `baobua`)
**Sites:** https://www.baobua.net/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Post/gallery page

## Quirks

- Multi-page posts: page count read from the last child of `div.nav-links` (defaults to 1), then pages loaded as `<url>?p=2`, `?p=3`, ... Appends `?p=` blindly, so a starting URL with a query string will break.
- Image links are the `href` of each `<figure><a>` (the full-size target, not the thumbnail).
- Dir name is the `span[itemprop=name]` text before the first `|`.
