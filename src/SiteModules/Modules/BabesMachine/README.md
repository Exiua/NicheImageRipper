# BabesMachine

**Parser:** `BabesMachineParser` (`ParserName`: `babesmachine`)
**Sites:** https://www.babesmachine.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery page

## Quirks

- Takes one `<img>` per table row in `div#gallery`; full-size URL derived by removing `tn_` and prefixing `https:`.
- Dir name is the link text inside the gallery's `<h2>`.
