# HentaiCosplays

**Parser:** `HentaiCosplaysParser` (`ParserName`: `hentai-cosplays`)
**Sites:** https://hentai-cosplays.com/
**Fetch method:** Browser (Selenium) page scrape; delegates video pages to another parser
**Supported pages:** Image gallery (paginated); `/video/` pages

## Quirks

- `/video/` URLs are rewritten to `porn-video-xxx.com` and handed to the PornVideoXXX parser via `ParseWith`.
- Follows the paginator (second-to-last `span` link) until there is no next page; each page is lazy loaded (scroll-by).
- Full-size URLs are derived by stripping the `/p=<n>` resize segment from image `src`.
- Next-page URLs are built against the hardcoded `https://hentai-cosplays.com` host.
