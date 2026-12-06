# ErosBerry

**Parser:** `ErosBerryParser` (`ParserName`: `erosberry`)
**Sites:** https://www.erosberry.com/
**Fetch method:** Browser (Selenium) page scrape, via the shared `GenericBabesGalleryParser` base
**Supported pages:** Gallery pages

## Quirks

- All parsing logic lives in `Generic/GenericBabesGalleryParser`; this class only supplies XPaths.
- Dir name: `//h1[@class='title']`. Images: `<img>` inside `//div[@class='block-post three-post flex']`.
- Full-size URLs are derived by stripping the `tn_` thumbnail prefix from each `src`.
