# Wnacg

**Parser:** `WnacgParser` (`ParserName`: `wnacg`)
**Sites:** https://www.wnacg.com/
**Fetch method:** FlareSolverr (Cloudflare bypass) + Browser (Selenium)
**Supported pages:** Gallery index `-index-` (`-slist-` URLs are rewritten to `-index-`)

## Quirks

- First page is loaded with `SolveParseAddCookies`; if the `<h2>` title is missing, the browser is refreshed and the page re-parsed.
- Paginates the gallery index via `span.next`, collecting per-image page links (hardcoded `https://www.wnacg.com` prefix).
- Each image page is fetched through FlareSolverr (`SolveParse`) with up to 350 ms jitter between requests; slow for large galleries.
- Protocol-relative image srcs get `https:` prepended.
