# SexyKittenPorn

**Parser:** `SexyKittenPornParser` (`ParserName`: `sexykittenporn`)
**Sites:** https://www.sexykittenporn.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery pages

## Quirks

- Visits each image's detail page (one browser navigation per image) to read the full-size `div.image-wrapper img` src; slow for large galleries.
- Image srcs are protocol-relative; `https:` is prepended.
