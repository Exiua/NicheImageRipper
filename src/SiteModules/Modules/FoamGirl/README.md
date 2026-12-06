# FoamGirl

**Parser:** `FoamGirlParser` (`ParserName`: `foamgirl`)
**Sites:** https://foamgirl.net/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery pages (`.html`, paginated)

## Quirks

- Page count from the `Last` link in `//div[@class='nav-links page_imges']`, falling back to the second-to-last link; subsequent pages are loaded by rewriting `.html` to `_N.html`.
- Images are link `href`s in `//div[@id='image_div']/p`.
- Dir name is the `item_title` `<h1>` truncated at the first `(`.
