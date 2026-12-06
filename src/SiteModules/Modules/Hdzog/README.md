# Hdzog

**Parser:** `HdzogParser` (`ParserName`: `hdzog`)
**Sites:** https://hdzog.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Video pages (single video)

## Quirks

- Returns one file: the `src` of `//video[@class='jw-video jw-reset']`, prefixed with `https://hdzog.com` (assumes a relative src).
- Dir name is `<h1.title-h1> (<id>)`, where `<id>` is URL path segment 4.
- Download filenames come from `Generic/GenericTubeSitesLinkRule` (penultimate URL segment), which lists `hdzog.com`.
