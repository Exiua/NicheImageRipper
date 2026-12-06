# AsmHentai

**Parser:** `AsmHentaiParser` (`ParserName`: `asmhentai`)
**Sites:** https://asmhentai.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery page

## Quirks

- Image URLs are generated, not scraped: base path taken from the first preview thumbnail, then `<base>/1.jpg` .. `<base>/<pages>.jpg` using the page count in `div.pages > h3`.
- Assumes every page is `.jpg`; galleries with other extensions will produce bad links.
