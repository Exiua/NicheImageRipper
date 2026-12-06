# Iwara

**Parser:** `IwaraParser` (`ParserName`: `iwara`)
**Sites:** https://www.iwara.tv/
**Fetch method:** JSON API via the `IwaraApiClient` library (`IwaraClient`)
**Supported pages:** Profile `/profile/<user>` only

## Quirks

- Login required: username/password from the `iwara` site config. The client is created in a static initializer and shared with the download strategy; missing credentials throw `RipperCredentialException` (surfacing as a type-initialization error).
- `/video/` URLs throw `NotImplementedException`; other URL shapes throw `FeatureNotSupportedException`.
- Profiles: pages through all user videos and images until a page returns fewer items than the limit. Dir name is `<name> (<userId>)`.
- Videos with an `EmbedUrl` (external host) add that URL; otherwise a `https://api.iwara.tv/video/<id>` link named `<title>.mp4` tagged with the `iwara` link info.
- Images resolve to `https://i.iwara.tv/image/original/<id>/<name>`; a missing image or empty file list aborts the rip.
- `IwaraDownloadStrategy` downloads `iwara` links via `IwaraClient.DownloadVideo` with a 250-500ms jitter sleep; private and not-found videos are skipped rather than failed.
