# CuteGirlPorn

**Parser:** `CuteGirlPornParser` (`ParserName`: `cutegirlporn`)
**Sites:** https://www.cutegirlporn.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery page (`ul.gal-thumbs`)

## Quirks

- Thumbnail -> full size: every `/t` in the thumbnail src is replaced with `/`, and `https://cutegirlporn.com` (no `www`) is prepended. Assumes relative srcs and no other `/t` in the path.
