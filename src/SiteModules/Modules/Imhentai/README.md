# Imhentai

**Parser:** `ImhentaiParser` (`ParserName`: `imhentai`)
**Sites:** https://imhentai.xxx/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery `/gallery/<id>/`; other URLs with the gallery id as 5th segment (e.g. reader pages)

## Quirks

- Non-`/gallery/` URLs are rewritten to `https://imhentai.xxx/gallery/<id>/`.
- Uses `Generate` mode: base URL from the first loaded lazy image's `data-src`, count from the second word of `li.pages`.
- Thumbnail lookup depends on lazy-load classes (`lazy filtered entered loaded` / `lazy entered loaded`).
