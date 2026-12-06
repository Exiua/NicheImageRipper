# Six9Tang

**Parser:** `Six9TangParser` (`ParserName`: `69tang`)
**Sites:** https://www.69tang.org/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Single video pages

## Quirks

- Takes the src of the `div.fp-player video` element.
- `Tang69LinkRule`: for `69tang.org` links, the filename is the second-to-last URL path segment.
