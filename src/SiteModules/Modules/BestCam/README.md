# BestCam

**Parser:** `BestCamParser` (no `ParserName`)
**Sites:** bestcam.tv (no `SupportedUrls` declared)
**Fetch method:** FlareSolverr (`SolveParse`) for page HTML + Browser (Selenium) network capture of HLS playlists
**Supported pages:** Video page; model page (`/model/`) is recognized but yields no files

## Quirks

- **Not registered:** does not implement `IHtmlParser` and declares no `ParserName`/`SupportedUrls`, so `HtmlParserFactory` will not discover it.
- Clicks `div.play-icon` and waits for `BestCamVideoCapturer` (a `PlaylistCapturer`) to see a `bestcam.tv` `.m3u8` response; first captured playlist is downloaded via ffmpeg with the page URL as referer.
- Output filename is the 5th URL segment of the playlist with `.m3u8` replaced by `.mp4`.
- Model pages only set the dir name; no media is collected.

## Helper files

- `BestCamVideoCapturer.cs`: network capture filter for `bestcam.tv` `.m3u8` responses; id = 5th URL segment without query.
