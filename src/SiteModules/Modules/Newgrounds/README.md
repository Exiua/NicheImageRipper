# Newgrounds

**Parser:** `NewgroundsParser` (`ParserName`: `newgrounds`)
**Sites:** https://newgrounds.com/ and any `*.newgrounds.com` user subdomain (`IWildcardSubdomainHtmlParser`)
**Fetch method:** Browser (Selenium) page scrape with lazy loading and in-page clicking.
**Supported pages:** User page (`<user>.newgrounds.com`); always rips the user's `/art` and `/movies`.

## Quirks

- Requires a cookie in the `newgrounds` site config (`Cookies[0]`), set as `vmk1du5I8m`; throws `MissingCookieException` otherwise. All other browser cookies are deleted first.
- Any URL is reduced to the user root; dir name from `a.user-link`. Art/movies are only ripped if the header has `/art` / `/movies` buttons.
- Art posts: multi-image `art-images` block, a clickable `art-view-gallery` (clicks "next" until a link repeats, clicking a blackout overlay if the click is intercepted), or a single `div.image img`.
- Movies: clicks the video barrier, opens Display Options and selects the highest resolution, then polls until the `<source>` src is no longer a `data:` URL. Without a video barrier it assumes emulated Flash and extracts the `swf:` URL from a script.
- Doc comment on `Parse` mistakenly says rule34.xxx.
