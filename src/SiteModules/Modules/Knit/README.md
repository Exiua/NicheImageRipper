# Knit

**Parser:** `KnitParser` (`ParserName`: `knit`)
**Sites:** https://xx.knit.bid/
**Fetch method:** Browser (Selenium) page scrape with lazy loading.
**Supported pages:** Gallery post (paginated via `/page/<n>`).

## Quirks

- Clicks the over-18 `agree-over18` button if present.
- Lazy loads (scroll-by, 1250 px increments, 2500 ms pause) and clicks the infinite-scroll `ias_trigger` "load more" until gone.
- If scroll height drops to <= 650 px the page is treated as reset: closes stray tabs (`CleanTabs`) and retries; throws after 5 resets.
- Image srcs are relative and prefixed with `https://xx-media.knit.bid`. Videos are also collected from `article#image-gallery` `<source>` tags.
- Further pages fetched as `<first 6 URL segments>/page/<n>` while a `li.next-page` exists.
- `XxMediaKnitBidLinkRule`: links on `xx-media.knit.bid` are downloaded via the browser (`LinkInfo.SeleniumImage`), filename = last URL segment.
