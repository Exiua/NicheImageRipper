# Meijuntu

**Parser:** `MeijuntuParser` (`ParserName`: `meijuntu`)
**Sites:** https://meijuntu.com/
**Fetch method:** Browser (Selenium) page scrape.
**Supported pages:** Gallery (`<id>.html`, one image per page).

## Quirks

- Page count from the second-to-last link in `div#pages`.
- Pages fetched as `<url without .html>-<n>.html`, 250 ms sleep per page; one image (`div.pictures img`) per page.
