# SpankBang

**Parser:** `SpankBangParser` (`ParserName`: `spankbang`)
**Sites:** https://spankbang.com/, https://spankbang.party/
**Fetch method:** Browser (Selenium) with player UI interaction; FlareSolverr (`SolveParseAddCookies`) if a block page is shown
**Supported pages:** Single video `/video/`, playlist `/playlist/` (treated as a single video if the first path segment contains `-`), search `/s/`; others throw "Unknown url type"

## Quirks

- `spankbang.party` URLs are rewritten to `spankbang.com`.
- Clicks the age-check button if present.
- For each video: clicks play (polling every 250ms until a play control appears), opens settings, picks the second quality item, then reads the `video#main_video_player_html5_api` src.
- Playlist/search pages navigate to each listed video in turn; dir name gets ` (<id>)` appended, where id is the first URL path segment.
- Relies on a long Tailwind class string for the quality menu button; fragile against site UI changes.
