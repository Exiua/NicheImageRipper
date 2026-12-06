# EightBoobs

**Parser:** `EightBoobsParser` (`ParserName`: `8boobs`)
**Sites:** https://www.8boobs.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery page (`div.gallery.clear`)

## Quirks

- Dir name is the second `div.title` inside `div#content`.
- Full-size URLs: strips `tn_` from the thumbnail src and prepends the protocol.
