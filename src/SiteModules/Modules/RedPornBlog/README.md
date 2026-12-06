# RedPornBlog

**Parser:** `RedPornBlogParser` (`ParserName`: `redpornblog`)
**Sites:** https://www.redpornblog.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery pages

## Quirks

- Subclasses `Generic/GenericBabesGalleryParser`; only supplies XPaths (title `//div[@id='pic-title']//h1`, images under `//div[@id='bigpic-image']`).
- Full-size URLs are derived by stripping the `tn_` thumbnail prefix from each `<img>` src.
