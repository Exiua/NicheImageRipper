# ApComics

**Parser:** `ApComicsParser` (`ParserName`: `apcomics`)
**Sites:** https://apcomics.org/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Comic/series page (all chapters)

## Quirks

- Waits up to 60s for the chapter list to render before parsing.
- Rips every chapter in the list, oldest first (list is reversed), into a single directory named after the series title.
- Each chapter page is lazy-loaded (scroll-by) before collecting images from `div.reading-content`.
