# MissAv123

**Parser:** `MissAv123Parser` (`ParserName`: `missav123`)
**Sites:** https://missav123.com/
**Fetch method:** FlareSolverr (`SolveParse`) for the title, then an external CSWebDriver service (`GetNetworkUrls`) to capture network URLs.
**Supported pages:** Video page.

## Quirks

- Requires `CSWebDriverUri` in config; otherwise throws `FeatureNotAvailableException`.
- Takes the first captured URL containing `playlist.m3u8`; downloaded with yt-dlp (`LinkInfo.M3U8YtDlp`), referer = page URL, filename = 4th URL segment + `.mp4`.
- Dir name from `div.mt-4 h1`, truncated at the first comma.
