# JapaneseAsmr

**Parser:** `JapaneseAsmrParser` (`ParserName`: `japaneseasmr`)
**Sites:** https://japaneseasmr.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Post page

## Quirks

- Downloads the fotorama nav images only.
- Download links (`div.download_links`, e.g. Mega) are not followed; they are recorded as `text:` entries. Following them is commented out because of Cloudflare.
