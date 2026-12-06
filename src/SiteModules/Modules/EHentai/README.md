# EHentai

**Parser:** `EHentaiParser` (`ParserName`: `e-hentai`, additional: `exhentai`)
**Sites:** https://e-hentai.org/, https://exhentai.org/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery page

## Quirks

- Login required (`RequiresLogin`): logs in through the e-hentai forums with credentials from the `e-hentai` site config, then visits exhentai.org to pick up cookies.
- Always rips from exhentai.org (`e-hentai.org` is rewritten). `INormalizingHtmlParser` normalizes exhentai URLs back to e-hentai for matching/storage.
- Paginates the gallery thumbnails (`div#gdt`) with 1s between pages, then visits each image page for `img#img`, sleeping 1s between images.
- `TimeSensitiveHtmlParser`: image URLs expire. Only the first 250 images (`MaxEntriesPerBatch`) are resolved per batch; the rest are placeholder invalid links filled in later via `UpdateLink`. The page-link list is stored so it isn't re-scraped. No partial saves.
- `EHentaiExpiredLinkErrorHandler`: a 403 during download waits 10s and throws `UrlExpiredException` to trigger link refresh.
- `EHentaiMinimumSizeValidator`: downloaded files under 1 KB are treated as expired links.
