# MicMicDoll

**Parser:** `MicMicDollParser` (`ParserName`: `micmicdoll`)
**Sites:** https://sex.micmicdoll.com/
**Fetch method:** Browser (Selenium) page scrape.
**Supported pages:** Blog post.

## Quirks

- Dismisses a JS alert on load if present.
- Dir name from `h3.post-title.entry-title`.
- Collects every `<a>` href in `div.post-body.entry-content` (not filtered to images).
