# HotGirl

**Parser:** `HotGirlParser` (`ParserName`: `hotgirl`)
**Sites:** https://hotgirl.asia/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery page

## Quirks

- If the URL lacks `stype=slideshow`, it is rewritten to `<first 4 path segments>/?stype=slideshow` and the browser navigates there, so all images are on one page.
- Images are `img.center-block.w-100`; dir name from `h3[itemprop=name]`.
