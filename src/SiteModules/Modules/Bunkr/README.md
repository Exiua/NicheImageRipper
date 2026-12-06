# Bunkr

**Parser:** `BunkrParser` (`ParserName`: `bunkr`)
**Sites:** https://bunkr.si/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Album `/a/<id>`; single file pages `/i/` (image), `/v/` and `/f/` (video/file), `/d/` (download)

## Quirks

- `ParameterizedHtmlParser`: other parsers can delegate Bunkr URLs to it. When called as a sub-parser the dir name is the placeholder `internal-use` (the caller's dir name wins).
- Album pages: visits every item page in the browser (500ms delay each). Relative item links are prefixed with a hardcoded `https://bunkr.cr`.
- Retries: reloads once on a `502 Bad Gateway` title; on WebDriver HTTP errors retries up to 4 times, regenerating the driver between attempts.
- Video/file and `/d/` items follow the download button to a second page to get the final link; video filename taken from the `<video>` src if present.
- Returns empty (with a warning) on the site's not-found page; unknown item types are skipped.
- Supports two page layouts (old/new Tailwind classes) via fallback XPaths for title, grid and buttons.

## Helper files

- `BunkrLinkRule.cs`: downloads from any `bunkr.*` / `bunkr-cache.*` URL use referer `https://get.bunkrr.su/`.
