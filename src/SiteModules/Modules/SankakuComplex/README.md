# SankakuComplex

**Parser:** `SankakuComplexParser` (`ParserName`: `sankakucomplex`)
**Sites:** https://www.sankakucomplex.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Blog/article posts (dir name from the entry title)

## Quirks

- Images come from `a.swipebox` hrefs; the first match is skipped.
- Protocol-relative links get `https:` prepended.
