# F5Girls

**Parser:** `F5GirlsParser` (`ParserName`: `f5girls`)
**Sites:** https://f5girls.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Album pages (paginated with `?page=N`)

## Quirks

- Paginates: page count is the number of `<li>` in `//ul[@class='pagination']` minus one; subsequent pages are loaded as `<url>?page=N` (any `?page=1` is stripped from the start URL first).
- Requires a pagination list to exist (`SelectSingleNodeOrThrow`).
- Dir name is the `<h1>` inside the third `//div[@class='container']`.
- Images from `//img[@class='album-image lazy']` `src`.
