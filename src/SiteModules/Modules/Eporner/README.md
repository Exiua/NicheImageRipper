# Eporner

**Parser:** `EpornerParser` (`ParserName`: `eporner`)
**Sites:** https://www.eporner.com/
**Fetch method:** Browser (Selenium) page scrape with lazy-load scrolling
**Supported pages:** Video `/video-...` or `/hd-porn/...`; profile `/profile/<name>`

## Quirks

- Video: takes a download link from `div#hd-porn-dload`, preferring the AV1 entry (second-to-last span with class `download-av1`), otherwise the last entry.
- Profile: detects which tabs exist ("Videos", "Pics / GIFs") and walks the paginated `uploaded-videos` and `uploaded-pics` lists (`a.nmnext`), then visits each video/gallery.
- Gallery thumbnails -> full size: strips the `_<size>` suffix from the filename, keeping the extension.
- Playlists are detected (`EpornerProfileSections.Playlists`) but not ripped (code commented out).
- Other URL types throw "Unknown Eporner URL type".
- `EpornerProfileSections.cs`: flags enum for the profile tabs.
- Updatable (`IUpdatableHtmlParser`): default `NewItemsOnly` skips loading videos and galleries ripped before (the profile lists are still paged in full); `FullDiff` loads them all again. Item keys are `video:<id>` for videos (download links aren't guaranteed stable) and `gallery:<id>/<index>` for gallery images. Profiles list newest first, so new items are placed at the start.
