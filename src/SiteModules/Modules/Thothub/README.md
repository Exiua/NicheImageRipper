# Thothub

**Parser:** `ThothubParser` (`ParserName`: `thothub`)
**Sites:** https://thothub.lol/
**Fetch method:** Browser (Selenium) page scrape with lazy loading
**Supported pages:** Video pages `/videos/...`; anything else is treated as an image album

## Quirks

- Requires a `PHPSESSID` cookie value in the site config (`Cookies[0]`); throws `MissingCookieException` otherwise. Any existing session cookie is replaced and the page refreshed.
- Videos: uses the `video.fp-engine` src, falling back to the `div.no-player` image if the src is empty.
- Albums: thumbnail paths `/main/200x150/` are rewritten to `/sources/`; if any image still has a `data:` placeholder, scrolls to top and re-lazy-loads until all are loaded (no retry limit).
- `ThothubLinkRule`: for `thothub.lol` links containing `/?rnd=`, `get_image`, or `get_file`, the filename is the second-to-last URL path segment.
