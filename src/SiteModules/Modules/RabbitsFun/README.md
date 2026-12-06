# RabbitsFun

**Parser:** `RabbitsFunParser` (`ParserName`: `rabbitsfun`)
**Sites:** https://www.rabbitsfun.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery pages

## Quirks

- Subclasses `Generic/GenericBabesGalleryParser`; only supplies XPaths (title `//h3[@class='watch-mobTitle']`, images under `//div[@class='gallery-watch']//li`).
- Full-size URLs are derived by stripping the `tn_` thumbnail prefix from each `<img>` src.
