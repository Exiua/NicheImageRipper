# Patreon

**Parser:** `PatreonParser` (`ParserName`: `patreon`)
**Sites:** https://www.patreon.com/
**Fetch method:** JSON API via the in-repo `PatreonApiClient` library (`https://www.patreon.com/api/posts`)
**Supported pages:** Creator page

## Quirks

- Requires a session cookie in the site config (`Cookies[0]`). Without one it throws.
- Directory name is the campaign name from the first API page, falling back to the last URL path segment.
- Files are deduplicated by media ID (not URL), and the API-provided filename is used.
