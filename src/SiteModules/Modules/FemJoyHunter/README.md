# FemJoyHunter

**Parser:** `FemJoyHunterParser` (`ParserName`: `femjoyhunter`)
**Sites:** https://www.femjoyhunter.com/
**Fetch method:** Browser (Selenium) page scrape, via the shared `HeaderTitleListGalleryParser` base
**Supported pages:** Gallery pages

## Quirks

- No site-specific code; all logic is in `Generic/HeaderTitleListGalleryParser` (dir name from `//header[@id='top']//h1`, images from link `href`s in the `list-gallery static css` `<ul>`).
