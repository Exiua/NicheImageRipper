# PornComics18

**Parser:** `PornComics18Parser` (`ParserName`: `porncomics18`)
**Sites:** https://porncomics18.com/
**Fetch method:** Browser (Selenium) page scrape with lazy loading per chapter
**Supported pages:** Comic/manga page with chapter list (WP-Manga layout)

## Quirks

- Sets the `wpmanga-adault=1` cookie, then waits up to 60 s for `ul.sub-chap-list`.
- Chapters are reversed so they run oldest first. Each is lazy-loaded (1250 px scroll steps).
- Image URLs come from `src` in `div.reading-content > div > img`.
- Updatable (`IUpdatableHtmlParser`): default `NewItemsOnly` only loads chapters not ripped before; `FullDiff` loads them all. Item keys are `chapter:<chapter path>/<pageIndex>` (see `Generic/ChapterItemKeys`).
