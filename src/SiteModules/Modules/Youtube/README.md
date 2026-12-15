# Youtube

**Parser:** `YoutubeParser` (`ParserName`: `youtube`; implements `INormalizingHtmlParser`, `ICustomSettingsHtmlParser`)
**Sites:** https://www.youtube.com/ (normalization also matches `youtube.com` and `youtu.be`)
**Fetch method:** Videos: external tool `yt-dlp --flat-playlist --dump-single-json`. Posts: HTTP, the page's `ytInitialData` JSON then `youtubei/v1/browse` continuations (`YoutubePostsScraper`). No browser (`RequiresNavigation => false`)
**Supported pages:** Single video, channel (whole or one tab: `/videos`, `/shorts`, `/streams`, `/posts`, `/community`), playlist

## Quirks

- Requires `yt-dlp` on PATH for videos; throws `FeatureNotAvailableException` if missing. `/posts` URLs don't need it.
- Only the Original filename scheme is supported; others log a warning. Videos are named `<title>.webm` with full filename cleaning; post images `<post id>_<index>.<ext>`.
- The input URL is trimmed to the channel/playlist/video, keeping `/channel|c|user/<id>` and an explicit tab (e.g. `/@channel/videos/foo` -> `/@channel/videos`, `/@channel/featured` -> `/@channel`).
- A bare channel URL makes yt-dlp return the channel's tabs (Videos, Shorts, Live) as nested playlists that all carry the channel id; their entries are flattened into one list of videos.
- Channel dir name is `<channel> (<uploader id>)`, falling back to `Unknown Channel`; single video dir name is the title. Posts use the same name, from the page's channel metadata.
- URL normalization keeps only the `v` query param.
- Posts (yt-dlp returns no entries for the posts tab): images from `backstageImageRenderer` and `postMultiImageRenderer` attachments; posts with a video, poll or only text are skipped, as are reposts of other channels' posts (`sharedPostRenderer`). Image URLs are rewritten to `=s0` for the original file (the page's sizing options crop and convert to WebP), and each image's extension comes from a HEAD request's Content-Type. Requests send `SOCS=CAI` to skip the EU consent page.
- Settings (`YoutubeSettings`): `IncludePosts` (default off) also rips the posts of a whole-channel URL, after the videos. A `/posts` URL always rips them; a specific video tab never does.
- `YoutubeLinkRule`: matches youtube.com/youtu.be links (e.g. found by other parsers), normalizes `youtu.be/<id>` and `/embed/<id>` to `watch?v=<id>`, uses the video id as filename, and tags links with `YoutubeLinkInfo.YoutubeVideo`.
- `YoutubeVideoDownloadStrategy`: downloads `YoutubeVideo` links via yt-dlp. On an age-restriction error, retries with cookies from `yt_cookies.txt` in AppData if that file exists.
- Updatable (`IUpdatableHtmlParser`): default `NewItemsOnly` only downloads items not ripped before (yt-dlp still lists the whole channel/playlist; post paging stops at the first page holding a known post); `FullDiff` returns them all. Video item keys are the `watch?v=<id>` URLs; post images are keyed `post:<post id>/<index>`. Channels list newest first, so new items are placed at the start; for `/playlist` URLs, at the end.
