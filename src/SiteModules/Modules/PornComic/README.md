# PornComic

**Parser:** `PornComicParser` (`ParserName`: `porncomic`)
**Sites:** https://www.porncomic.io/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Comic/manga page with chapter list (WP-Manga layout)

## Quirks

- Sets the `wpmanga-adault=1` cookie to bypass the adult gate, then waits up to 60 s for the chapter list.
- Chapter list comes from `ul.main.version-chap.no-volumn`, falling back to `ul.sub-chap-list`. Chapters are processed in page order (not reversed).
- Image URLs come from `data-src` (trimmed) in `div.reading-content > div > img`.
- Updatable (`IUpdatableHtmlParser`): default `NewItemsOnly` only loads chapters not ripped before; `FullDiff` loads them all. Item keys are `chapter:<chapter path>/<pageIndex>` (see `Generic/ChapterItemKeys`).
