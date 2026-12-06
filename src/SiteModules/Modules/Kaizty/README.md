# Kaizty

**Parser:** `KaiztyParser` (`ParserName`: `kaizty`)
**Sites:** https://www.kaizty.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery (multi-page)

## Quirks

- Dir name is the `h2` text with the first 15 chars (`Kaizty Photos: `) dropped and anything from ` |` removed.
- Follows the "Next" link in `ul.pagination-site`; next-page URLs are built on the hardcoded `https://www.kaizty.com` host.
- Images in `div.contentme` with query strings stripped; non-`https` sources are skipped.
