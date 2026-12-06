# Quatvn

**Parser:** `QuatvnParser` (`ParserName`: `quatvn`)
**Sites:** https://quatvn.love/
**Fetch method:** Browser (Selenium) page scrape, with clicks to switch video tabs
**Supported pages:** Post pages containing an image gallery, a video playlist, a single video player, or tabbed video content

## Quirks

- `QuatvnWebDriverPreferenceProvider` forces a non-headless browser for this site.
- Waits up to 120s for a playlist/player/tablist to appear; refreshes and retries up to 4 times, then throws "Failed to load page" (a gallery teaser also counts as loaded).
- Tabbed pages: reads the JSON `data-item` attribute of each tab panel for video sources, closing the player and clicking the next tab between reads.
- Galleries: full-size image URLs come from the HTML-decoded JSON in the `data-g1-gallery` attribute (`full` field).
- Single player: video sources come from the player container's `data-item` JSON.
- Closes extra browser tabs for `quatvn.love` (`CleanTabs`) after parsing.
