# CherryNudes

**Parser:** `CherryNudesParser` (`ParserName`: `cherrynudes`)
**Sites:** https://www.cherrynudes.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery/article page (`div.article__gallery-images`)

## Quirks

- Dir name is the `<title>` text up to the first `-`.
- Image URLs are the `href`s of the anchors in the gallery (full-size links, not thumbnails).
- Computes a `www` -> `cdn` rewritten URL (`contentUrl`) but never uses it.
