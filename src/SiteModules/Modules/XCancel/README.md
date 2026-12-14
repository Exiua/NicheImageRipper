# XCancel

**Parser:** `XCancelParser` (`ParserName`: `xcancel`)
**Sites:** https://xcancel.com/
**Fetch method:** FlareSolverr (`SolveParse`) page scrape
**Supported pages:** User profile (always rewritten to `/<user>/media`)

## Quirks

- Nitter-style Twitter/X frontend; no login needed.
- Dir name is the profile username with the leading `@` stripped.
- Collects `a.still-image` hrefs and `<video><source>` srcs from each `timeline-item` (the class has a trailing space in the XPath, matching the site markup).
- Paginates via the `show-more` link, appending its query to the `/media` base URL.
- Random 1-3.5 s delay between pages, multiplied by 10 every 10th page.
- No anti-bot page detection yet (TODO in code).
- Updatable (`IUpdatableHtmlParser`): default `NewItemsOnly` stops paging after a page whose (non-pinned, with-media) tweets were all ripped before; `FullDiff` pages through the whole timeline. Item keys are `post:<statusId>/<index>` from each item's `a.tweet-link` (falling back to the URL without one), as the proxied media URLs depend on the instance. New items are placed at the start (the timeline is newest first).
