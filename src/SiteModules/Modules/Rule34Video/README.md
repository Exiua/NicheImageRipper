# Rule34Video

**Parser:** `Rule34VideoParser` (`ParserName`: `rule34video`)
**Sites:** https://rule34video.com/
**Fetch method:** Browser (Selenium) plus an external CSWebDriver service for page fetches and pagination; FlareSolverr (`SolveParse`) for individual video pages in model/search listings
**Supported pages:** Single video `/video/...`, model page `/models/...`, search `/search/...`; anything else throws "Unknown page type"

## Quirks

- Requires the CSWebDriver feature (`Config.CSWebDriverUri` must be set); otherwise throws `FeatureNotAvailableException`.
- Clicks the "continue" popup button if present, and sends cookie `kt_rt_popAccess=1` with the CSWebDriver request.
- Model/search pages paginate by having CSWebDriver press the "next" pager button until it returns empty content; waits for any `blockUI` overlay to clear first.
- Takes the first link in the last download block of `#tab_video_info` (assumed highest quality).
- Files are named `<video title>.mp4`.
- Copies the browser's cookies into the `Cookie` request header for downloads.
- `Rule34VideoLinkRule`: for `rule34video.com` download links, the filename comes from the `download_filename=` query parameter.
