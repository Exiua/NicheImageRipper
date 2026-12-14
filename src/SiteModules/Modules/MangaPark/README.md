# MangaPark

**Parser:** `MangaParkParser` (`ParserName`: `mangapark`)
**Sites:** https://mangapark.net/
**Fetch method:** FlareSolverr for the series page (`SolveParseAddCookies`), then Browser (Selenium) for chapters.
**Supported pages:** Manga series page.

## Quirks

- Sets an `nsfw=2` cookie in both FlareSolverr and the browser to show NSFW content.
- Chapter list is scraped from `div[data-name='chapter-list']` and reversed (oldest first); chapter links are prefixed with `https://mangapark.net`.
- Each chapter waits for `div[data-name='image-item']` before reading image srcs.
- Updatable (`IUpdatableHtmlParser`): default `NewItemsOnly` only loads chapters not ripped before; `FullDiff` loads them all. Item keys are `chapter:<chapter path>/<pageIndex>` (see `Generic/ChapterItemKeys`).
