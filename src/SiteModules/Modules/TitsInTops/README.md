# TitsInTops

**Parser:** `TitsInTopsParser` (`ParserName`: `titsintops`)
**Sites:** https://titsintops.com/
**Fetch method:** Browser (Selenium) page scrape; HttpClient for sendvid/imgur resolution; Imgur JSON API (`https://api.imgur.com/3/image/<hash>`)
**Supported pages:** Forum thread (XenForo), all pages

## Quirks

- Login required (`RequiresLogin`). `SiteLoginHelper` logs in through the browser at `/phpBB2/index.php?login/login` using the `titsintops` site config credentials; returns false with a warning if none are set.
- Browser cookies are copied into the `cookie` request header.
- Follows thread pagination via the `pageNav-jump--next` link.
- Per post collects: `<img>` srcs (http only), `<video><source>` (prefixed with site URL), attachments (`a.file-preview`), embedded iframes, and outbound links.
- Embedded iframes: only Imgur is handled, and it needs an `imgur` site config `Key` (Client-Id). Without it, all embeds are skipped with a warning.
- Outbound links: `sendvid.com` links are resolved to the direct video source; all other external links are saved via `ExternalLinkExtractor.SaveExternalLinks` instead of downloaded.
- `TitsInTopsLinkRule`: for site URLs ending in `/` (attachment URLs), derives the filename from the penultimate path segment, turning `name-jpg.123/` into `name.jpg` (jpg/png/webp/mp4/mov/avi/wmv).
