# Porn3dx

**Parser:** `Porn3dxParser` (`ParserName`: `porn3dx`)
**Sites:** https://porn3dx.com/
**Fetch method:** Browser (Selenium) page scrape with lazy loading, then each post is visited in the browser.
**Supported pages:** User/profile page (posts listed as `#gallery-<n>`)

## Quirks

- Requires the `porn3dx_session` cookie in the site config (`MissingCookieException` otherwise). It is injected into the browser.
- Collects posts by walking element IDs `gallery-0`, `gallery-1`, ... until one is missing.
- Per post: waits (5 s steps, no limit) until an iframe or `<picture>` appears, closing an overlay ad and stray tabs (`CleanTabs`) while waiting.
- Videos: only `iframe.mediadelivery.net` iframes are used. The link is encoded as `<video src>{<maxQuality>}<iframeUrl>` and handled by the `IframeMediaDelivery` module's link rule.
- Images: `<picture><img>` URLs on `m.porn3dx.com`, excluding avatars and thumbnails.
