# HotStunners

**Parser:** `HotStunnersParser` (`ParserName`: `hotstunners`)
**Sites:** https://www.hotstunners.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery page

## Quirks

- Full-size URLs derived from thumbnails in `div.gallery_janna2` by removing `tn_`; `src` is protocol-relative so the protocol is prefixed.
