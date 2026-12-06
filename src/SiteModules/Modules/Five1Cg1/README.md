# Five1Cg1

**Parser:** `Five1Cg1Parser` (`ParserName`: `51cg1`)
**Sites:** https://51cg1.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Post pages

## Quirks

- Collects every `<img src>` inside `//div[@class='post-content']`; dir name from the `post-title` `<h1>`.
- Only `<img>` elements are collected (no `<video>` handling).
