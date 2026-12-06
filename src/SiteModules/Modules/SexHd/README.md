# SexHd

**Parser:** `SexHdParser` (`ParserName`: `sexhd`)
**Sites:** https://sexhd.pics/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery pages

## Quirks

- Dir name is the text after the first `:` in the `div.photobig h4` heading.
- The first `div.relativetop` entry is skipped; image URLs are the relative `<a>` hrefs with `https://sexhd.pics` prepended.
