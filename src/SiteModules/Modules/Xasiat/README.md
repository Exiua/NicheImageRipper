# Xasiat

**Parser:** `XasiatParser` (`ParserName`: `xasiat`)
**Sites:** https://www.xasiat.com/
**Fetch method:** Browser (Selenium) page scrape with lazy loading + DOM interaction for videos
**Supported pages:** Album `/albums/...`, video `/videos/...`

## Quirks

- Any other URL type throws `RipperException("Unknown URL type")`.
- Albums: image links are the `<a>` hrefs in `div.images`.
- Videos: clicks the player's play button, waits for `<video>`, forces the settings menu open via injected JS and picks the HD option if present (warns otherwise), then takes the `<video>` src.
- `XasiatLinkRule` (`PenultimateSegmentLinkRule`): for `xasiat.com` links, the filename is the penultimate URL path segment.
