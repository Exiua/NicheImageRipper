# AsianViralHub

**Parser:** `AsianViralHubParser` (`ParserName`: `asianviralhub`)
**Sites:** https://asianviralhub.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Single video page

## Quirks

- Video-only: takes the `src` of the page's `<video>` element (250ms delay before parsing).
- Dir name is the `<h1>` text plus ` (<id>)`, where the id is the 5th `/`-separated segment of the URL.
