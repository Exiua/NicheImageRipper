# Jpg5

**Parser:** `Jpg5Parser` (`ParserName`: `jpg5`)
**Sites:** https://jpg5.su/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Album `/a/...`, single image `/img/...`, other listing pages (e.g. user profile; dir name from `div.header`)

## Quirks

- Derives from `ParameterizedHtmlParser`, so other parsers can hand it a jpg5 URL directly.
- "Page not found" pages return an empty RipInfo with dir name `Not Found` instead of failing.
- Listings: follows `a[data-pagination=next]` until none; full-size URLs by removing `.md` from thumbnails.
- If a listing page shows a `500 I...` error (likely rate limiting), waits 5s and refreshes once.
- Single images use the viewer `img`; if it is missing or still `loading.svg`, the obfuscated download-button `href` is decoded with `ObfuscationUtility.DeobfuscateJpg5Href` (base64 -> hex -> XOR with a hardcoded key).
- Updatable (`IUpdatableHtmlParser`): default `NewItemsOnly` stops paging after a listing page whose images were all ripped before; `FullDiff` reads every page. Item keys are the image URL path, as images move between `simpN` hosts and domains. Listings are most recent first, so new items are placed at the start.
