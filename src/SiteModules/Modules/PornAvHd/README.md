# PornAvHd

**Parser:** `PornAvHdParser` (`ParserName`: `pornavhd`)
**Sites:** https://pornavhd.com/
**Fetch method:** FlareSolverr (`SolveParseAddCookies`) for the page, then the browser loads the player iframe with network capture.
**Supported pages:** Video page

## Quirks

- Reuses `SexBjCamVideoCapturer` from the `SexBjCam` module, which captures `master.m3u8`.
- The playlist link gets a Referer of the iframe's origin.
- Busy-waits for a captured playlist with no delay or timeout.
