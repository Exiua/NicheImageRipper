# Abxxx

**Parser:** `AbxxxParser` (`ParserName`: `abxxx`)
**Sites:** https://abxxx.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Single video page

## Quirks

- Video-only: grabs the `src` of the page's single `<video>` element and prefixes it with a hardcoded `https://abxxx.com`.
- Dir name is the `<h1>` text plus ` (<id>)`, where the id is the 5th `/`-separated segment of the URL (e.g. `https://abxxx.com/<section>/<id>/...`).
