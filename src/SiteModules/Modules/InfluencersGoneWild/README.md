# InfluencersGoneWild

**Parser:** `InfluencersGoneWildParser` (`ParserName`: `influencersgonewild`)
**Sites:** https://influencersgonewild.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Post page

## Quirks

- Lazy loads with scroll-by (625px increments, 1s pause).
- Collects `img` and `video > source` from the entry content; relative image paths get the hardcoded `https://influencersgonewild.com` prefix.
- Code comment notes videos are collected but cannot actually be downloaded.
