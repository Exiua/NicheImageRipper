# FourKHd

**Parser:** `FourKHdParser` (`ParserName`: `4khd`)
**Sites:** https://www.4khd.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery pages (paginated as `<url>/N`)

## Quirks

- Lazy loads until `//ul[@class='page-links']` appears; page count is its `<li>` count (1 if absent). Subsequent pages are loaded as `<url>/N`.
- Image links come from `//div[@id='basicExample']` (fallback `//div[@id='basicE']`) anchors, with query strings stripped.
- Filters out unrelated images: keeps only links containing the leading `[a-zA-Z0-9-]+` run of the first image's filename.
- Loop also loads one page past the last (`<url>/<numPages+1>`) before exiting.
- Dir name from the first `<h3>`.
