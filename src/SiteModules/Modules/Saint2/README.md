# Saint2

**Parser:** `Saint2Parser` (no `ParserName`/`SupportedUrls`; subclasses `ParameterizedHtmlParser`)
**Sites:** saint2 embed pages (no domain declared)
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** `/embed/...` only; any other URL throws "Unhandled url"

## Quirks

- Does not implement `IHtmlParser`, so it is not registered as a site parser; usable only if another parser instantiates it directly with a URL.
- Follows the player's download control link, then takes the first `<a>` on that page as the file URL.
- Dir name is hardcoded to `Saint2 Video`.
- `SaintLinkRule`: download links containing `saint.to` get referer `https://saint.to/`.
