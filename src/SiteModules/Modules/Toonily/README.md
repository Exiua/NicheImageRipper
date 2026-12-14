# Toonily

**Parser:** `ToonilyParser` (`ParserName`: `toonily`)
**Sites:** https://toonily.me/, https://toonily.com/
**Fetch method:** Browser (Selenium) page scrape with lazy loading
**Supported pages:** Series page (all chapters)

## Quirks

- Reads the chapter list from the series page and visits every chapter, oldest first (list is reversed).
- Each chapter page is lazy-loaded (5000px increments, 1 s pause), so large series are slow.
- Images from `div.reading-content > div > img`. All chapters go into one directory named after the series title.
- Uses non-throwing `SelectSingleNode(...)!`, so layout changes surface as null reference errors.
- Updatable (`IUpdatableHtmlParser`): default `NewItemsOnly` only loads chapters not ripped before; `FullDiff` loads them all. Item keys are `chapter:<chapter path>/<pageIndex>` (see `Generic/ChapterItemKeys`).
