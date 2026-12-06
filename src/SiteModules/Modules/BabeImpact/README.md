# BabeImpact

**Parser:** `BabeImpactParser` (`ParserName`: `babeimpact`)
**Sites:** https://www.babeimpact.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery page

## Quirks

- Visits every image's own page (one browser navigation per image) to read the full-size `src` from `div.image-wrapper`; slow for large galleries.
- Image page links are built with a hardcoded `https://babeimpact.com` prefix (no `www`); image `src` gets `https:` prefixed.
- Dir name is `(<sponsor>) <title>`, sponsor being the second link in `div.c`.
