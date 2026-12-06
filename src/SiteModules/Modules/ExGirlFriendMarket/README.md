# ExGirlFriendMarket

**Parser:** `ExGirlFriendMarketParser` (`ParserName`: `exgirlfriendmarket`)
**Sites:** https://www.exgirlfriendmarket.com/
**Fetch method:** Browser (Selenium) page scrape, via the shared `GenericBabesGalleryParser` base
**Supported pages:** Gallery pages

## Quirks

- All parsing logic lives in `Generic/GenericBabesGalleryParser`; this class only supplies XPaths.
- Dir name: `//div[@class='title-area']//h1`. Images: `<img>` inside `//div[@class='gallery']//a[@class='thumb exo']`.
- Full-size URLs are derived by stripping the `tn_` thumbnail prefix from each `src`.
