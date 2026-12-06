# VGen

**Parser:** `VGenParser` (no `ParserName`/`SupportedUrls`; does not implement `IHtmlParser`)
**Sites:** None declared
**Fetch method:** Browser (Selenium) DOM interaction
**Supported pages:** Profile showcase

## Quirks

- Not registered: it lacks `IHtmlParser` and static metadata, so it is effectively dead code.
- Dir name from the profile display name. Clicks each showcase tile in the masonry grid, reads the `<img>`s from the gallery modal, then closes it via a hashed CSS class selector (`sc-389b16ca-0 kmkUyu ...`) that is likely stale.
- Waits for the gallery modal in an unbounded retry loop.
