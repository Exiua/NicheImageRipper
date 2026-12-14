# SteamCommunity

**Parser:** `SteamCommunityParser` (`ParserName`: `steamcommunity`)
**Sites:** https://steamcommunity.com/
**Fetch method:** Steam API via `SteamApiClient` (SteamKit2); no page scraping
**Supported pages:** User workshop files `/profiles/<steamid>/...` or `/id/<vanity>/...` (with `?appid=`), single workshop item or collection `/sharedfiles/filedetails/?id=<id>`

## Quirks

- Requires the SteamCmd feature (checked by running `steamcmd +login anonymous +quit`).
- Requires a Steam username in the site config (`Login`); downloads also require the password.
- Implements `INormalizingHtmlParser`: URLs are reduced to `filedetails/?id=<id>` or `<path>?appid=<n>`. URLs with no query string or no `appid` throw, even though `Parse` itself would default `appid` to 431960 (Wallpaper Engine).
- Dir name: persona name (profiles), vanity string (`/id/`), or item title / id (workshop items).
- Links are placeholder URLs `https://steamcommunity.com/<appId>|<fileId>` tagged with `SteamCommunityLinkInfo.SteamCommunity`; `SteamCommunityDownloadStrategy` handles them by logging in and downloading the workshop file into the target folder (filename resolved at download time).
- The download strategy returns failure (for retry) on 503 (after a 2.5s wait), `AsyncJobFailedException`, and socket errors.
- Apps other than Wallpaper Engine are noted in the source as not really supported.
- Updatable (`IUpdatableHtmlParser`): default `NewItemsOnly` only downloads workshop items not ripped before (the item list is a single API listing, so nothing is skipped while parsing); `FullDiff` returns them all and downloads again items whose `time_updated` changed (item version). Item keys are the stable `<appId>|<fileId>` link URLs. A user's items are listed most recently updated first, so new items are placed at the start; for a collection, at the end.
