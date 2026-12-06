# NovoPorn

**Parser:** `NovoPornParser` (`ParserName`: `novoporn`)
**Sites:** https://www.novoporn.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery page

## Quirks

- Directory name is the `<h2>` in `section.outer-section`, cut at the first `porn` and trimmed.
- Full-size URLs are made by removing `tn_` from the thumbnail `src`.
