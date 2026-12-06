# Xsnvshen

**Parser:** `XsnvshenParser` (`ParserName`: `xsnvshen`)
**Sites:** https://www.xsnvshen.com/
**Fetch method:** Browser (Selenium) DOM interaction
**Supported pages:** Album page

## Quirks

- Reads the page count from `em#time span`, then clicks `span#next` page by page (1 s wait each), collecting `img#bigImg` srcs.
- Throws `RipperException` if an image src is missing on any page.
- Downloads use a referer built from the first two path segments of the album URL.
