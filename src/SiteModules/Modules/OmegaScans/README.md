# OmegaScans

**Parser:** `OmegaScansParser` (`ParserName`: `omegascans`)
**Sites:** https://omegascans.org/
**Fetch method:** Browser (Selenium) with network capture to find the series ID, then JSON API (`https://api.omegascans.org/chapter/query`), then a browser scrape of each chapter.
**Supported pages:** Series page (`/series/<slug>`)

## Quirks

- `OmegaScansVideoCapturer` captures the page's own `api.omegascans.org/chapter/query` request to get `series_id`. If nothing is captured, the rip fails.
- Chapter list is paged at 30 per page through the API (rate-limited client), then reversed so chapters run oldest first.
- Lazy-loads both the series page (waits up to 60 s for the chapter grid) and each chapter page.
- Each chapter load retries forever on `WebDriverException`, regenerating the driver between attempts.
- Uses `nameReuse: true` because files are numbered per chapter and would otherwise overwrite each other.
- Chapters without `div.container` are skipped. Image URLs come from `src`, falling back to `data-src`.
- Updatable (`IUpdatableHtmlParser`): default `NewItemsOnly` only loads chapters not ripped before; `FullDiff` loads them all. Item keys are `chapter:<API chapter id>/<pageIndex>` (see `Generic/ChapterItemKeys`). Paid chapters have no images, so they are loaded again on each update until they become free.
