# AHottie

**Parser:** `AHottieParser` (`ParserName`: `ahottie`)
**Sites:** https://ahottie.net/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery page

## Quirks

- Follows pagination: keeps loading the last link in the pagination bar while its `aria-label` starts with `Next`.
- Images are the `<img>` tags directly under `div#main > div.my-2`; dir name is the yellow `<h1>` title.
