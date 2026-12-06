# Avav19

**Parser:** `Avav19Parser` (`ParserName`: `avav19`)
**Sites:** https://avav19.com/
**Fetch method:** FlareSolverr page scrape; HLS download via ffmpeg (inherited)
**Supported pages:** Single video page

## Quirks

- Subclass of `Av19aParser` (see `../Av19a`); `Parse` just calls the base implementation, so the same hardcoded playlist host and referer apply.
