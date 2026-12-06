# LeakedBb

**Parser:** `LeakedBbParser` (`ParserName`: `leakedbb`)
**Sites:** https://leakedbb.com/
**Fetch method:** Browser (Selenium) page scrape.
**Supported pages:** Forum thread/post.

## Quirks

- Dir name from `div.flow-text.left h1`.
- Images are direct `<img>` children of `div.post_body.scaleimages`.
- `postimg.cc` links are opened in the browser and resolved to the `a#download` href (query string stripped).
