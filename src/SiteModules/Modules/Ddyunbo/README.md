# Ddyunbo

No parser. Provides `DdyunboLinkRule` (`RuleName`: `ddyunbo`), an `ISiteLinkRule` for media URLs from other parsers.

- Matches any URL containing `ddyunbo.com`.
- Downloads as HLS via ffmpeg (`LinkInfo.M3U8Ffmpeg`).
- Filename is the second-to-last path segment + `.mp4`.
