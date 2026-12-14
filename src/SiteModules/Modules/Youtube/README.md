# Youtube

**Parser:** `YoutubeParser` (`ParserName`: `youtube`; implements `INormalizingHtmlParser`)
**Sites:** https://www.youtube.com/ (normalization also matches `youtube.com` and `youtu.be`)
**Fetch method:** External tool: `yt-dlp --flat-playlist --dump-single-json` (no browser; `RequiresNavigation => false`)
**Supported pages:** Single video, channel/playlist (anything yt-dlp returns `entries` for)

## Quirks

- Requires `yt-dlp` on PATH; throws `FeatureNotAvailableException` if missing.
- Only the Original filename scheme is supported; others log a warning. Files are named `<title>.webm` with full filename cleaning.
- The input URL is truncated to its first path segment before being passed to yt-dlp (e.g. `/@channel/videos` -> `/@channel`).
- Channel dir name is `<channel> (<uploader id>)`, falling back to `Unknown Channel`; single video dir name is the title.
- URL normalization keeps only the `v` query param.
- `YoutubeLinkRule`: matches youtube.com/youtu.be links (e.g. found by other parsers), normalizes `youtu.be/<id>` and `/embed/<id>` to `watch?v=<id>`, uses the video id as filename, and tags links with `YoutubeLinkInfo.YoutubeVideo`.
- `YoutubeVideoDownloadStrategy`: downloads `YoutubeVideo` links via yt-dlp. On an age-restriction error, retries with cookies from `yt_cookies.txt` in AppData if that file exists.
- Updatable (`IUpdatableHtmlParser`): default `NewItemsOnly` only downloads videos not ripped before (yt-dlp still lists the whole channel/playlist); `FullDiff` returns them all. Item keys are the `watch?v=<id>` URLs, which only depend on the video id. Channels list newest first, so new videos are placed at the start; for `/playlist` URLs, at the end.
