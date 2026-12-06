# SpaceMiss

**Parser:** `SpaceMissParser` (`ParserName`: `spacemiss`)
**Sites:** https://spacemiss.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Gallery posts

## Quirks

- Images are the `<a>` hrefs inside a WordPress gallery `<figure>` matched by an exact, long class string; breaks if the theme's class list changes.
