# Hitomi

**Parser:** `HitomiParser` (`ParserName`: `hitomi`)
**Sites:** https://hitomi.la/
**Fetch method:** Static gallery data via `HitomiClient` (`ltn.<cdn>/galleries/<id>.js`); no browser (`RequiresNavigation => false`).
**Supported pages:** Gallery or reader URL (`/<type>/<title>-<id>.html`, `/reader/<id>.html`, `/galleries/<id>.html`).

## Quirks

- hitomi has no API. `HitomiClient` reads the CDN domain (`domain2`) from `ltn.<cdn>/common.js` (cached 1h; `hitomi.la/common.js` is an outdated copy without it, so it isn't used) and the routing table from `gg.js` (cached 60s).
- Full-size URL: `https://w{1 + gg.m(id)}.<cdn>/{gg.b}/{id}/{hash}.webp`, where `id` is the hash's last character then the two before it, as hex. Avif is the same on `a{n}`. The `aa`/`ba` hosts the reader script builds don't resolve. Originals aren't served, so pages are always webp, which is served even when a file's `haswebp` is missing.
- Thumbnails: `https://{a + gg.m(id)}tn.<cdn>/avifsmalltn/{last}/{two before}/{hash}.avif` (`HitomiClient.GetThumbnailUrl`).
- `HitomiLinkRule`: downloads from the CDN need `Referer: https://hitomi.la/`.
- `gg.b` rotates often. URLs are built at parse time, so a very long queue wait before download could hit 404s; re-rip in that case.
- Output matches nhentai: pages named by position, zero-padded to at least 3 digits, plus a `ComicInfo.xml` (title, artists, groups, parodies, characters, `female:`/`male:` tags, type as `Genre`, language, upload date, Japanese title, page sizes) as a `data:` link.
