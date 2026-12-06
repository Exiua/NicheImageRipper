# Everia

**Parser:** `EveriaParser` (`ParserName`: `everia`)
**Sites:** https://everia.club/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Single post/gallery pages

## Quirks

- Lazy loads the page (`ScrollBy`) before scraping.
- Images are selected from a WordPress gallery `<figure>` matched by its full, exact class string (`wp-block-gallery ... wp-block-gallery-3 ...`); brittle if the site changes gallery markup.
- Dir name from `//h1[@class='single-post-title entry-title']`.
