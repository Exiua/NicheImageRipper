# Manganato

**Parser:** `ManganatoParser` (`ParserName`: `manganato`; additional name `chapmanganato`)
**Sites:** https://readmanganato.com/, https://manganato.com/ (`IMultiSiteHtmlParser`)
**Fetch method:** Browser (Selenium) page scrape.
**Supported pages:** Manga series page.

## Quirks

- Dir name from `div.story-info-right h1`.
- Starts at the last entry of the chapter list (first chapter) and follows the "next chapter" button (`a.navi-change-chapter-btn-next`) until none remains.
- Images from `div.container-chapter-reader img`.
