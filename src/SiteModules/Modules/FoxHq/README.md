# FoxHq

**Parser:** `FoxHqParser` (`ParserName`: `foxhq`)
**Sites:** https://www.foxhq.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery pages

## Quirks

- Dir name from the first `<h1>`, falling back to the first `<h2>` if empty.
- Images are link `href`s inside `//div[@class='thumb simple']`.
