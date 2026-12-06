# EightSe

**Parser:** `EightSeParser` (`ParserName`: `8se`)
**Sites:** https://tw.8se.me/
**Fetch method:** Browser (Selenium) page scrape plus element interaction for videos
**Supported pages:** Photo album `/.../id-<id>.html`

## Quirks

- Dir name: album title from `div.info-card.photo-detail div.text` + ` - (<id>)`.
- Videos: clicks through the in-page MP4 player (`div.mp4-player-in-photo`, "next" button) collecting each `<video>` src.
- Image list is paginated (`a.pager-btn.pager-next`); each entry is an image page that is then visited to get the full image (`div.container/img`), with a 2.5s pause every 100 images to avoid rate limiting.
- Album title, image page links and video links are cached to `eightsecache.json` so an interrupted rip skips the listing step. The cache is not keyed by URL: any existing cache is used regardless of which album is being ripped. Deleted after a successful parse.
- Videos are appended after all images.
