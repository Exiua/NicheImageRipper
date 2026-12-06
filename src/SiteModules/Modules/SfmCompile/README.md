# SfmCompile

**Parser:** `SfmCompileParser` (`ParserName`: `sfmcompile`)
**Sites:** https://sfmcompile.club/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Archive/listing pages (dir name from the archive title, double quotes removed)

## Quirks

- Follows the "next" link to collect items from every page of the listing.
- Items with an inline `<video>` use the link inside it; otherwise the parser opens the item page and reads the `<video><source>` src.
- Inline-video items are added to the list twice (once inside the branch and again after it), so those URLs are duplicated.
