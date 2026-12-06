# BabeCentrum

**Parser:** `BabeCentrumParser` (`ParserName`: `babecentrum`)
**Sites:** https://www.babecentrum.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery page

## Quirks

- Full-size URLs derived from thumbnails by removing `tn_` and prefixing `https:` (assumes protocol-relative `src`).
- Dir name is built by joining the `cufontext` word nodes inside `h1.pageHeading` (Cufon-rendered title).
- Takes every `<img>` in the first `<table>` on the page.
