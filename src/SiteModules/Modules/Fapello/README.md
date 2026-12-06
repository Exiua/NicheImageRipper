# Fapello

**Parser:** `FapelloParser` (`ParserName`: `fapello`)
**Sites:** https://fapello.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Model/profile pages

## Quirks

- Lazy loads the page (`ScrollBy`, increment 1250px) to pull in infinite-scroll content.
- Full-size URLs are derived by removing `_300px` from thumbnail `src`s in `//div[@id='content']`.
- Dir name from the profile `<h2>` header.
