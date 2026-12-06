# Morazzia

**Parser:** `MorazziaParser` (`ParserName`: `morazzia`)
**Sites:** https://www.morazzia.com/
**Fetch method:** Browser (Selenium) page scrape.
**Supported pages:** Gallery.

## Quirks

- Subclasses `Generic/GenericBabesGalleryParser`: dir name from `h1.title`, images from `<img>` inside `div.block-post.album-item a`, with the `tn_` thumbnail prefix stripped to get full size.
