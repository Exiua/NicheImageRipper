# Shameless

**Parser:** `ShamelessParser` (`ParserName`: `shameless`)
**Sites:** https://shameless.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Single video pages

## Quirks

- The video URL is pulled from the `video_url` field of the inline `var flashvars = {...}` player script.
- `ShamelessLinkRule`: for `shameless.com` links, the filename is URL path segment index 8.
