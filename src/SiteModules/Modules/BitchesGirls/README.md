# BitchesGirls

**Parser:** `BitchesGirlsParser` (`ParserName`: `bitchesgirls`)
**Sites:** https://bitchesgirls.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Album page

## Quirks

- Pagination: keeps loading `<url>/<page>` while an `a#loadMore` button is present.
- Collected links are the `href`s of `a.post-container` entries in `div.albumgrid` (post page URLs, not direct image `src`s), so downloads depend on those links resolving to media.
