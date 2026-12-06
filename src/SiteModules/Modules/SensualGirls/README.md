# SensualGirls

**Parser:** `SensualGirlsParser` (`ParserName`: `sensualgirls`)
**Sites:** https://www.sensualgirls.org/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Album pages

## Quirks

- Subclasses `Generic/GenericBabesGalleryParser`; only supplies XPaths (title `//a[@class='albumName']`, images under `//div[@id='box_289']//div[@class='gbox']`).
- Full-size URLs are derived by stripping the `tn_` thumbnail prefix from each `<img>` src.
- The image container XPath is tied to a fixed element id (`box_289`).
