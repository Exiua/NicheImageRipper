# Rule34Video

**Parser:** `Rule34VideoParser` (`ParserName`: `rule34video`)
**Sites:** https://rule34video.com/
**Fetch method:** FlareSolverr (`SolveParse`) for all page fetches, including pagination and individual video pages; the browser (Selenium) is only navigated along and used for its cookies
**Supported pages:** Single video `/video/...`, model page `/models/...`, search `/search/...`; anything else throws "Unknown page type"

## Quirks

- Requires the FlareSolverr feature (`Config.FlareSolverrUri` must be set); otherwise throws `FeatureNotAvailableException`.
- Sends cookie `kt_rt_popAccess=1` with every FlareSolverr request to skip the age verification popup.
- Model/search pages paginate via the ajax "next" pager button: its `data-block-id` and `data-parameters` are turned into a KVS async block request (`?mode=async&function=get_block&block_id=...`), falling back to the button's `href` if it is a real link. Stops when there is no next button.
- Takes the first link in the last download block of `#tab_video_info` (assumed highest quality).
- Files are named `<video title>.mp4`.
- Copies the browser's cookies into the `Cookie` request header for downloads.
- `Rule34VideoLinkRule`: for `rule34video.com` download links, the filename comes from the `download_filename=` query parameter.
- Updatable (`IUpdatableHtmlParser`): default `NewItemsOnly` skips loading video pages ripped before (listings are still paged in full); `FullDiff` loads them all again. Item keys are `video:<id>` from the video page URL, since download links carry a hash. New items are placed at the start (model/member pages list newest first).
