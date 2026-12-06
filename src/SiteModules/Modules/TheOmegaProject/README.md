# TheOmegaProject

- **Parser:** `TheOmegaProjectParser` (`ParserName`: `theomegaproject`)
- **Sites:** https://www.theomegaproject.org/
- **Fetch method:** Browser (Selenium) page scrape
- **Supported pages:** Gallery pages

## Quirks

- Dir name is the second `h2.section-title` heading, truncated before the first "Porn"/"porn".
- Images are the `<img>` srcs in the `div.lightgallery` thumbnail grid, used as-is (no thumbnail-to-full rewrite).
