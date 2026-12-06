# JkForum

**Parser:** `JkForumParser` (`ParserName`: `jkforum`)
**Sites:** https://www.jkforum.net/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Forum thread

## Quirks

- Parses after a 1s delay.
- Images from the first post body (`td.t_f`), full size obtained by removing `.thumb.jpg`.
- Videos are not supported (TODO in code).
