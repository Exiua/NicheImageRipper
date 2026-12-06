# NoodleMagazine

**Parser:** `NoodleMagazineParser` (`ParserName`: `noodlemagazine`)
**Sites:** https://noodlemagazine.com/
**Fetch method:** FlareSolverr (`SolveParseAddCookies`), then the Selenium browser drives the JW Player to get the video `src`.
**Supported pages:** Single video `/watch/...`; any other page is treated as a video list (`//div[@id='list_videos']`).

## Quirks

- Clicks play, settings, then the first quality button (assumed to be highest) in the JW Player. Each click is tried 4 times, 250 ms apart.
- Has an unbounded retry loop (TODO in code): failures to find the settings button retry forever. The quality button gives up after 3 failures.
- If the resolved `src` has neither `rs=` nor `url=`, the page is refreshed and the whole process restarts via `goto` (no retry cap).
- Deleted videos (`alert_warning` div) are skipped with a warning. On a single-video page this returns an empty rip.
- List pages: each video is loaded in sequence via `https://noodlemagazine.com<href>`.
