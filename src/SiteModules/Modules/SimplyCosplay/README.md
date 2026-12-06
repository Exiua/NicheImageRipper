# SimplyCosplay

**Parser:** `SimplyCosplayParser` (`ParserName`: `simply-cosplay`)
**Sites:** https://www.simply-cosplay.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery pages and single-image pages

## Quirks

- Waits 5s, then clicks the view button (`button.btn btn-default`) if present.
- Galleries (with a swiper): images come from `data-src` attributes with the `thumb_` prefix removed.
- Single image (no swiper): uses the `div.image-wrapper img` src.
