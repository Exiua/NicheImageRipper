# KoreanBj

**Parser:** `KoreanBjParser` (`ParserName`: `koreanbj`)
**Sites:** https://ww1.koreanbj.club/
**Fetch method:** Browser (Selenium) + network capture of HLS playlists (`KoreanBjVideoCapturer`).
**Supported pages:** Video post.

## Quirks

- Dir name from `h2.entry-title`. Page is refreshed after network capture is configured.
- Three player variants, chosen by which element appears first:
  - iframe in `#responsive-player`: reads the iframe's `<video>` src; if it is a `blob:` URL, uses the captured playlist (filename from the `pp` param, referer = iframe src).
  - `video#player`: uses its `<source>` src directly.
  - Neither: either clicks through a JW Player iframe (closes popups, clicks play, cleans popup tabs until the player is playing) and uses the captured playlist, decoding a URL-encoded `mu` param if present (filename from `t` param, referer hardcoded to `https://jilliandescribecompany.com/`); or, for `div.responsive-player`, uses the captured playlist (filename = 4th URL segment, referer `https://ww1.koreanbj.club/`).
- Playlist links are downloaded with yt-dlp (`LinkInfo.M3U8YtDlp`).
- Playlist polling loops have no timeout; they refresh the page every 4th empty poll (250 ms apart).
- `KoreanBjVideoCapturer` captures responses containing `master.m3u8`, `master.txt` or `ppcheck-prox.php?pp=`.
