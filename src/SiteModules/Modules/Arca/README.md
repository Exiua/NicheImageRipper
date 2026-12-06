# Arca

**Parser:** `ArcaParser` (`ParserName`: `arca`)
**Sites:** https://arca.live/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Article/post page

## Quirks

- Collects both `<img>` and `<video>` sources from the article body (`div.fr-view.article-content`).
- Image URLs are rewritten to full size: query string stripped and `?type=orig` appended.
- Protocol-relative URLs (`//...`) get the protocol prepended.
