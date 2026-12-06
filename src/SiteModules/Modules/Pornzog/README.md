# Pornzog

**Parser:** `PornzogParser` (`ParserName`: `pornzog`)
**Sites:** https://pornzog.com/
**Fetch method:** Browser (Selenium). Switches into the player iframe and scrapes it.
**Supported pages:** Video page (ID taken from URL path segment 4)

## Quirks

- Reads the title from the live DOM (`h2.title.video-title`), switches into the `iframe[@allowfullscreen]`, and prefixes the iframe origin to the relative JW Player `<video src>`.
- Sets no Referer (`referer: null`).
