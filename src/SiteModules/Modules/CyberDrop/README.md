# CyberDrop

**Parser:** `CyberDropParser` (`ParserName`: `cyberdrop`)
**Sites:** https://cyberdrop.me/
**Fetch method:** FlareSolverr (`SolveParseAddCookies`) for the initial page, then Browser (Selenium) for per-file pages
**Supported pages:** Album `/a/<id>`, file `/f/<id>`, embed `/e/<id>`

## Quirks

- `ParameterizedHtmlParser`, so other parsers can delegate CyberDrop links to it.
- Dir name from `h1#title`, falling back to `[CyberDrop] <last URL segment>`.
- Albums: visits each file page and waits (up to 120s) for `a#downloadBtn`; retries indefinitely (1s delay) until the button has an `href`.
- Embeds: reads `video#player`, re-soupifying with a wait if it isn't present on the FlareSolverr result.
- Other URL types throw "Unknown CyberDrop url type".
