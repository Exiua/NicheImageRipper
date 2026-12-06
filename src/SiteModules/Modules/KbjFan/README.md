# KbjFan

**Parser:** `KbjFanParser` (`ParserName`: `kbjfan`)
**Sites:** https://www.kbjfan.com/
**Fetch method:** Browser (Selenium) page scrape, clicking through episode buttons in the browser.
**Supported pages:** Video post (single video or multi-episode post).

## Quirks

- Dir name from `h1.article-title > a`.
- Multi-episode posts (`featured-video-episode`): clicks each `a[data-index=N]` button and re-reads the `<video>` src after a 250 ms delay.
- A missing `<video>` or the Plyr placeholder (`https://cdn.plyr.io/static/blank.mp4`) counts as failure; clears cookies and refreshes the page, up to 4 attempts, then throws.
- Retry re-uses the original soup rather than re-parsing after refresh, so retries may not see new content.
