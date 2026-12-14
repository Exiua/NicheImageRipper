# Archivebate

**Parser:** `ArchivebateParser` (`ParserName`: `archivebate`)
**Sites:** https://www.archivebate.com/, https://archivebate.com/, https://archivebate.cc/
**Fetch method:** Browser (Selenium); video URL pulled from the player iframe via browser interaction
**Supported pages:** Single video page; profile page (`/profile/<name>`, all posts)

## Quirks

- Clicks the `#verify` button on load before parsing; fails if it is not present.
- Video URL is obtained by switching into the player iframe, removing overlay divs, clicking the VideoJS play button and reading `<video src>` (up to 4 attempts with 1s/5s sleeps). Deleted/unavailable videos are skipped with a log message.
- Profile pages: walks all pagination pages to collect post URLs, then visits each post (250ms delay) in the browser.
- Implements `ICacheOwner`: post URL lists are cached in `archivebateCache.json` (working directory) keyed by profile name. Writing the cache overwrites it with only the current profile. `ClearCache()` deletes the file.
- Dir name: performer + title for single videos; profile display name for profiles.
- Downloads use no referer and allow up to 30 concurrent downloads. Code notes the download URL must match the one used by the webdriver or it 403s.
- Updatable (`IUpdatableHtmlParser`): default `NewItemsOnly` skips loading posts ripped before (the whole profile is still paged, and `archivebateCache.json` is ignored on update rips so new posts aren't hidden); `FullDiff` loads every post again. Item keys are `video:<post path>`, since the player's video URLs aren't permanent. Profiles list newest first, so new items are placed at the start.
