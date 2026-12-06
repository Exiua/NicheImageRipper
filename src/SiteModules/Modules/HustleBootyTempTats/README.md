# HustleBootyTempTats

**Parser:** `HustleBootyTempTatsParser` (`ParserName`: `hustlebootytemptats`)
**Sites:** https://hustlebootytemptats.com/
**Fetch method:** Browser (Selenium) page scrape with browser interaction
**Supported pages:** Post page with a Galleria slideshow, or an embedded video

## Quirks

- Clicks the Galleria pause button if present, then parses after a 1s delay.
- If Galleria thumbnails exist, full-size URLs are derived by removing `/cache` and the `-nggid...` suffix.
- Otherwise, if a "next" nav button exists, clicks through the slideshow (1s per step) collecting new image `src`s until no new images appear.
- Otherwise falls back to the first `<iframe>` `src` (likely a YouTube embed).
