# PmvHaven

**Parser:** `PmvHavenParser` (`ParserName`: `pmvhaven`)
**Sites:** https://pmvhaven.com/
**Fetch method:** Browser (Selenium) with network capture of HLS playlists
**Supported pages:** Video `/video/...`, profile `/profile/...`. Other URLs throw `FeatureNotSupportedException`.

## Quirks

- Sets an `ageVerified=true` cookie, refreshes, and clicks the age-confirm button if one is shown.
- `PmvHavenCapturer` captures `master.m3u8` responses. Links are downloaded with `LinkInfo.M3U8Ffmpeg` and named `<URL path segment 4>.mp4`.
- Profiles: clicks the "Next page" nav button until it is missing or disabled, then opens each video in turn (250 ms delay).
- Directory name is the second `<h1>` on the page.
