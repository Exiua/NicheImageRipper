# ImgBox

**Parser:** `ImgBoxParser` (`ParserName`: `imgbox`)
**Sites:** https://imgbox.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery page

## Quirks

- Full-size URLs derived from thumbnails: `thumbs2` -> `images2`, `_b` -> `_o`.
- Dir name is the gallery `h1` text before ` - `.
