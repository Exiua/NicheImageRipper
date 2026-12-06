# GirlsReleased

**Parser:** `GirlsReleasedParser` (`ParserName`: `girlsreleased`)
**Sites:** https://girlsreleased.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Set pages

## Quirks

- Waits 5 s after page load before scraping (`delay: 5000`).
- Dir name is `{Site} SetName [Model]`, built from the first three `//a[@class='separate']` links; site name is the part before the first `.`, title-cased.
- Thumbnails are rewritten to full size (`/t/` -> `/i/`, `t.imx` -> `i.imx`).
