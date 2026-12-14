# RedGifs

**Parser:** `RedGifsParser` (`ParserName`: `redgifs`)
**Sites:** https://www.redgifs.com/
**Fetch method:** Browser (Selenium) to load and lazy-load the user page, then JSON API at `https://api.redgifs.com/v2/gifs?ids=...`
**Supported pages:** User pages (dir name from `h1.userName`)

## Quirks

- Waits 3s, then lazy-loads (scroll by 1250px) to collect all tiles in `div.tileFeed`.
- Post IDs are taken from the last path segment of each tile link (fragment stripped) and queried in chunks of 100.
- Uses a temporary bearer token from `https://api.redgifs.com/v2/auth/temporary`, cached via `TokenManager` for 24h.
- Downloads the `hd` URL of each gif.
- `RedgifsAuthHeaderModifier` adds the `Authorization: Bearer` header to any download URL containing `redgifs`.
- API calls use a shared rate-limited `HttpClient` with the configured User-Agent.
- Updatable (`IUpdatableHtmlParser`): default `NewItemsOnly` only looks up gifs not ripped before (the page is still lazy-loaded in full); `FullDiff` looks up every gif. Item keys are `gif:<id>` (lowercase). New items are placed at the start (the user page is newest first).
