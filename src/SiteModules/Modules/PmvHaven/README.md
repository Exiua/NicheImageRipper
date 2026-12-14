# PmvHaven

**Parser:** `PmvHavenParser` (`ParserName`: `pmvhaven`)
**Sites:** https://pmvhaven.com/
**Fetch method:** JSON API via `PmvHavenClient` (no browser navigation)
**Supported pages:** Video `/video/<slug>_<id>`, playlist `/playlists/<id>`, profile `/profile/<userId>`. Other URLs throw `FeatureNotSupportedException`.

## Quirks

- The video id is the part of the slug after the last `_`.
- Links use the HLS `hlsMasterPlaylistUrl` with `LinkInfo.M3U8Ffmpeg`. The original upload (`videoUrl`) is only used when a video has no HLS playlist, because it returns 403 for some videos.
- Files are named `<title>_<id>.mp4`.
- Video listings (`/api/videos?uploader=<userId>`) don't include the HLS playlist, so profiles fetch `/api/video/<id>` for each video.
- Playlists and profiles page through the API with `page=` until `hasMore`/`hasNext` is false.
- Directory name is the video title, playlist name, or the profile's username (`/api/users/<userId>`).
- Updatable (`IUpdatableHtmlParser`): default `NewItemsOnly` skips fetching the details of profile videos ripped before (the listing is still paged in full); `FullDiff` fetches them all again. Item keys are `video:<id>`, since stream URLs aren't guaranteed to stay the same. Profiles list newest first, so new items are placed at the start; playlists add new items at the end.
