# Gyrls

**Parser:** `GyrlsParser` (`ParserName`: `gyrls`)
**Sites:** http://www.gyrls.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery posts

## Quirks

- `SupportedUrls` uses `http://`, not `https://`.
- Images are link `href`s in `//div[@id='gallery-1']`; dir name from `//h1[@class='single_title']`.
