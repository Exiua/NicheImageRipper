# XxxTube

**Parser:** `XxxTubeParser` (`ParserName`: `x-x-x`)
**Sites:** https://x-x-x.tube/
**Fetch method:** Browser (Selenium) page scrape + DOM interaction
**Supported pages:** Video `/videos/<id>/...`, album `/albums/<id>/...`

## Quirks

- Other categories throw `RipperException("Unknown category")`.
- Videos: clicks the player UI (`div.fp-ui`) to start playback, retrying on Selenium `UnknownErrorException` and closing popup tabs via `CleanTabs("x-x-x.tube")`; then reads the `<video>` src (up to 4 waits of 30 s).
- Albums: waits for the gallery, lazy-loads (1250px increments, 500 ms pause), and collects `<a>` hrefs in `#albumGallery`. Logs a warning if the count differs from the page's stated image count.
- Dir name is the title text before the first comma, plus ` (<id>)`.
