# SilkenGirl

**Parser:** `SilkenGirlParser` (`ParserName`: `silkengirl`)
**Sites:** https://www.silkengirl.com/ (a source comment also mentions silkengirl.net, but only .com is declared)
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery pages

## Quirks

- Subclasses `Generic/GenericBabesGalleryParser`; only supplies XPaths (title `//h1[@class='title']` or `//div[@class='content_main']//h2`, images under `//div[@class='thumb_box']`).
- Full-size URLs are derived by stripping the `tn_` thumbnail prefix from each `<img>` src.
