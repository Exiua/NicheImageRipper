# Cdn

No parser. Provides `ISiteLinkRule` implementations that recognise raw media URLs from video CDNs (typically produced by other parsers) and assign a download method and filename.

| Rule (`RuleName`) | Matches | Download method | Filename |
|---|---|---|---|
| `MiloCdnCentaurusLinkRule` (`milocdn-centaurus`) | `milocdn.com` or `cdn-centaurus.com` URLs containing `master.m3u8` | `M3U8YtDlp` | value of `t=` query param + `.mp4` |
| `OkCdnVkvdLinkRule` (`okcdn-vkvd`) | `//vkvd...okcdn.ru` URLs | `MpegDash` | value of `id=` + `.mp4`, else second-to-last `.`-segment + `.mp4` |
| `PlayhlsLinkRule` (`playhls`) | `playhls.com/` | default | value of `&id=` + `.mp4` |
| `SendvidLinkRule` (`sendvid`) | `sendvid.com` URLs containing `.m3u8` | `M3U8Ffmpeg` | 7th `/`-segment of the URL (index 6) |

## Quirks

- Filename extraction is plain string splitting; URLs missing the expected parameter or segment will throw.
