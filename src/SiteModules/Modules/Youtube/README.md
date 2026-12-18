# Youtube

**Parser:** `YoutubeParser` (`ParserName`: `youtube`; implements `INormalizingHtmlParser`, `ICustomSettingsHtmlParser`, `IInteractiveLoginHtmlParser`)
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
- Settings (`YoutubeSettings`): `IncludePosts` (default off) also rips the posts of a whole-channel URL, after the videos. A `/posts` URL always rips them; a specific video tab never does. `UseCookies` (default off): see below.
- `YoutubeLinkRule`: matches youtube.com/youtu.be links (e.g. found by other parsers), normalizes `youtu.be/<id>` and `/embed/<id>` to `watch?v=<id>`, uses the video id as filename, and tags links with `YoutubeLinkInfo.YoutubeVideo`.
- `YoutubeVideoDownloadStrategy`: downloads `YoutubeVideo` links via yt-dlp, paced with `--sleep-requests 1 --sleep-interval 3 --max-sleep-interval 8`. Cookies (`yt_cookies.txt` in AppData) are sent with every download when the `UseCookies` setting is on (default off, to keep the account out of heavy downloading); otherwise only on a retry after an age-restriction error. When YouTube throttles ("confirm you're not a bot", HTTP 403/429), waits 1, 2, 5, then 10 minutes between retries of the same video before failing it.
- Cookies (`YoutubeCookies`, `IInteractiveLoginHtmlParser`): the site config editor's Paste cookies / Clear cookies buttons save or delete `yt_cookies.txt`. Accepts a Netscape cookies.txt export (tabs pasted as spaces are repaired, the header is added if missing) or a `Cookie:` header, whose pairs become `.youtube.com` cookies expiring in a year. Rejected if no cookie is for youtube.com.
- Updatable (`IUpdatableHtmlParser`): default `NewItemsOnly` only downloads items not ripped before (yt-dlp still lists the whole channel/playlist; post paging stops at the first page holding a known post); `FullDiff` returns them all. Video item keys are the `watch?v=<id>` URLs; post images are keyed `post:<post id>/<index>`. Channels list newest first, so new items are placed at the start; for `/playlist` URLs, at the end.
