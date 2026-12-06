# Tsumino

**Parser:** `TsuminoParser` (`ParserName`: `tsumino`)
**Sites:** https://www.tsumino.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery entry `/entry/<id>`

## Quirks

- Reads the page count from `#Pages`, then loads each reader page by rewriting `/entry/` to `/Read/Index/` with `?page=N`.
- One browser load per image, with a 3 s delay each.
- Unescapes `&amp;` in image srcs.
