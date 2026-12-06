# Inven

**Parser:** `InvenParser` (`ParserName`: `inven`)
**Sites:** https://www.inven.co.kr/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Board post page

## Quirks

- Implements `ISubdomainSignificantHtmlParser` (3 significant domain labels) and `IRefererOverrideHtmlParser` with an empty referer override (no referer sent for downloads).
- Images are the `img` tags in `#powerbbsContent` with query strings stripped.
