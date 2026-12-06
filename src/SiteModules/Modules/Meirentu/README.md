# Meirentu

**Parser:** `MeirentuParser` (`ParserName`: `meirentu`)
**Sites:** https://meirentu.cc/
**Fetch method:** Browser (Selenium) page scrape.
**Supported pages:** Gallery (paginated).

## Quirks

- Follows the last `div.page a` while its text is `下页` ("next page"); links prefixed with `https://meirentu.cc`.
- Images from `div.content_left img`.
- Download referer = the gallery's first-page URL (page suffix `-<n>` stripped, `.html` ensured).
