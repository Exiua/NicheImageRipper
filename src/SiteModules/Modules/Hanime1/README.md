# Hanime1

**Parser:** `Hanime1Parser` (`ParserName`: `hanime1`)
**Sites:** https://hanime1.me/
**Fetch method:** External CSWebDriver service (`CSWebDriverClient.Client` at `Config.CSWebDriverUri`); responses parsed via `Soupify(response)`. Not scraped from the Selenium driver.
**Supported pages:** Video `/watch?...`, search results `/search?query=...`

## Quirks

- Any other page type throws `FeatureNotSupportedException`.
- Video URL: rewrites `watch?` to `download?`, waits for `//a[@download]`, and takes the first link's `data-url` (highest quality).
- Search: page count from `skip-page-wrapper`; pages fetched as `<url>&page=N`; entries de-duplicated, then each resolved to a video URL with 250 ms between entries.
- Search dir name is the URL-decoded `query` parameter; video dir name from the first `<h3>`.
- `INormalizingHtmlParser`: hanime1.me URLs are normalized by stripping `&page=...`.
- The download-button retry loop (4 attempts) re-parses the same response without refetching, so retries cannot succeed if the first parse fails.
