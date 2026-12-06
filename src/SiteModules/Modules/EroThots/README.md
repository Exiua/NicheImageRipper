# EroThots

**Parser:** `EroThotsParser` (`ParserName`: `erothots`)
**Sites:** https://erothots.co/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** GIF pages (`/gif/`), video pages (`/video/`), albums (everything else, e.g. `/a/`)

## Quirks

- `/gif/` and `/video/` pages yield a single file from the page's `<video><source>`; dir name from `//h1[@class='mb-0 title']`.
- Albums take image URLs from the `data-src` attribute of links in `//div[@class='album-gallery']`; dir name from the `head-title` span.
- Any URL that isn't `/gif/` or `/video/` is treated as an album (the `/a/` check is commented out).
