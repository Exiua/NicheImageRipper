# BabesAndBitches

**Parser:** `BabesAndBitchesParser` (`ParserName`: `babesandbitches`)
**Sites:** https://www.babesandbitches.net/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery page

## Quirks

- Full-size URLs derived from `a.gallery-thumb` thumbnails by removing `tn_` and prefixing `https:`.
- Dir name is `h1#title` text truncated before the word `picture`.
