# SimpCity

**Parser:** `SimpCityParser` (`ParserName`: `simpcity`)
**Sites:** https://simpcity.su/, https://www.simpcity.su/
**Fetch method:** FlareSolverr (`SolveParseAddCookies`) for the first page, then Browser (Selenium) with lazy loading for later pages; embedded file-host links are delegated to other parsers
**Supported pages:** Forum threads (dir name from the thread title)

## Quirks

- Requires the `dontlikebots_user` cookie value in the site config (`Cookies[0]`); throws `MissingCookieException` otherwise.
- `www.` is stripped from the URL before loading.
- Follows "next page" links through every page of the thread; on the "SimpCity - Rate Limit" page it waits 30s and refreshes.
- Collects post `<img>` srcs (`.md` removed for full size; inline `data:image/gif` emojis ignored) and `<video>` srcs (`-mobile` removed).
- saint2.pk videos are rewritten to `https://simp2.saint2.pk/api/download.php?file=<id>`.
- Links whose host matches a delegatable domain (e.g. Bunkr/GoFile/PixelDrain), plus `iframe.saint-iframe` embeds, are resolved through `CreateParser` and inserted in post order; 250ms delay between resolves.
- If the WebDriver becomes unresponsive while resolving, the driver is regenerated and the link retried once.
- Parsed posts are cached in `simpcitycache.json` (keyed by URL) so an interrupted rip skips re-scraping; the cache is deleted on success. Implements `ICacheOwner`.
