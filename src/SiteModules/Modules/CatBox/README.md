# CatBox

**Parser:** `CatBoxParser` (`ParserName`: `catbox`)
**Sites:** https://catbox.moe/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Album page (title in `div.title > h1`, media in `div.imagecontainer`)

## Quirks

- Logs a warning on every run that support is experimental.
- Only collects `<video>` elements directly under the image container; `<img>` entries are not picked up.
