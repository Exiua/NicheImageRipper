# Flickr

**Parser:** `FlickrParser` (`ParserName`: `flickr`)
**Sites:** https://www.flickr.com/
**Fetch method:** Browser (Selenium) page scrape, plus embedded JSON (`script.modelExport`) on each photo page
**Supported pages:** Photostream pages

## Quirks

- Lazy loads each photostream page and follows `//a[@rel='next']` until there is no next page, collecting photo page links.
- Visits every photo page individually and parses the `photoModel` JSON from `//script[@class='modelExport']`; takes `descendingSizes[0].url` (largest size).
- If the `photoModel` JSON isn't present yet, the photo page is reloaded with a doubling delay (starting at 100 ms) with no retry cap.
- Slow on large photostreams (one browser load per photo).
- Dir name from the first `<h1>`.
- Updatable (`IUpdatableHtmlParser`): default `NewItemsOnly` stops paging after a photostream page whose photos were all ripped before and only loads photo pages not ripped before; `FullDiff` loads them all. Item keys are `photo:<photo id>` (from the photo page URL, and from the `<id>_<secret>_<size>` image filename), falling back to the image URL. The photostream lists newest first, so new items are placed at the start.
