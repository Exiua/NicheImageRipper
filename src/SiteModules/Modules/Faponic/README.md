# Faponic

**Parser:** `FaponicParser` (`ParserName`: `faponic`)
**Sites:** https://faponic.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Model/profile pages

## Quirks

- Lazy loads the page (`ScrollBy`, 1000 ms pause) before scraping.
- Each post in `//div[@id='content']` is either an image (`<img src>`) or a video (`a.play-video2`); video posts are visited individually and the first `<source>` `src` is taken.
- Dir name from the link in `//div[@class='author-content']`.
- Updatable (`IUpdatableHtmlParser`): default `NewItemsOnly` skips loading video posts ripped before (the whole profile is still scrolled); `FullDiff` loads them all. Item keys are the image URL for images and `post:<post path>` for videos, so a video post is recognised before it is loaded. The profile lists newest first, so new items are placed at the start.
