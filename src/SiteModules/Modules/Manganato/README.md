# Manganato

**Parser:** `ManganatoParser` (`ParserName`: `manganato`; additional name `chapmanganato`)
**Sites:** https://readmanganato.com/, https://manganato.com/ (`IMultiSiteHtmlParser`)
**Fetch method:** Browser (Selenium) page scrape.
**Supported pages:** Manga series page.

## Quirks

- Dir name from `div.story-info-right h1`.
- Starts at the last entry of the chapter list (first chapter) and follows the "next chapter" button (`a.navi-change-chapter-btn-next`) until none remains.
- Images from `div.container-chapter-reader img`.
- Updatable (`IUpdatableHtmlParser`): default `NewItemsOnly` only loads chapters not ripped before; `FullDiff` loads them all. Item keys are `chapter:<chapter path>/<pageIndex>` (see `Generic/ChapterItemKeys`). On an update the walk starts at the first chapter not ripped before. Any ripped chapter it reaches after that is loaded (to find the next link) but not ripped again.
