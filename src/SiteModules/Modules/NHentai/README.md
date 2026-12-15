# NHentai

**Parser:** `NHentaiParser` (`ParserName`: `nhentai`)
**Sites:** https://nhentai.net
**Fetch method:** JSON API via `NHentaiApi` (`NHentaiClient`, `https://nhentai.net/api/v2`); no browser (`RequiresNavigation => false`).
**Supported pages:** Gallery or reader URL (`/g/<id>/...`).

## Quirks

- Uses the API key from the `nhentai` site config (`Key`) when set, for higher rate limits. The client paces requests and backs off on 429s up to the configured max backoff; still rate limited afterwards throws.
- Image URLs = CDN server (from the API's CDN config, never hardcoded) + page path, spread round-robin across servers, ordered by page number.
- Dir name: English title, then pretty title, then the gallery id.
- Output is laid out to be zipped straight into a `.cbz`: pages are named by position, zero-padded to at least 3 digits (`001.jpg`, ...), ignoring the filename scheme, and a `ComicInfo.xml` is added holding the title, tags (`Tags`), artists (`Writer`/`Penciller`), groups (`Teams`), parodies (`SeriesGroup`), characters, category (`Genre`), language (`LanguageISO`), upload date, scanlator, Japanese title (`LocalizedSeries`) and page sizes. It is delivered as a `data:application/xml;base64` link so the Base64 download strategy writes it.
- `NHentaiUserAgentRule`: sends `NicheImageRipper (+https://github.com/Exiua/NicheImageRipper)` as User-Agent to all `nhentai.net` hosts (API and CDN).
- `NHentaiRateLimitRule`: limits image downloads from `nhentai.net` (incl. subdomains) to 4 requests/second.
