# GirlsOfDesire

**Parser:** `GirlsOfDesireParser` (`ParserName`: `girlsofdesire`)
**Sites:** https://www.girlsofdesire.org/
**Fetch method:** Browser (Selenium) page scrape, via the shared `GenericBabesGalleryParser` base
**Supported pages:** Gallery pages

## Quirks

- All parsing logic lives in `Generic/GenericBabesGalleryParser`; this class only supplies XPaths.
- Dir name: `//a[@class='albumName']`. Images: `<img>` inside `//div[@id='gal_10']//td[@class='vtop']`.
- Full-size URLs are derived by stripping the `tn_` thumbnail prefix from each `src`.
