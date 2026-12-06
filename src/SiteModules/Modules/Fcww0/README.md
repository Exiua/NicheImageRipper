# Fcww0

**Parser:** `Fcww0Parser` (`ParserName`: `fcww0`)
**Sites:** https://fcww0.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Video pages (single video)

## Quirks

- Returns a single file: the `src` of the page's `<video>`. Dir name from `//div[@class='headline']/h1`.
- `Fcww0LinkRule` (link rule `fcww0`): for any URL containing `fcww0.com`, the download filename is the penultimate URL path segment (`PenultimateSegmentLinkRule`).
