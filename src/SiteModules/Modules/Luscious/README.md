# Luscious

**Parser:** `LusciousParser` (`ParserName`: `luscious`)
**Sites:** https://www.luscious.net/
**Fetch method:** Browser (Selenium) for the title, then GraphQL JSON API at `https://members.luscious.net/graphqli/`.
**Supported pages:** Album, video (`/videos/`).

## Quirks

- `members.` URLs are rewritten to `www.`.
- Album/video id = last `_`-separated part of the 5th URL segment.
- Albums: `PictureQuery` paged until `has_next_page` is false; uses `url_to_original`.
- Videos: `getVideoInfo`, picks highest available of 1080p/720p/360p/240p.
