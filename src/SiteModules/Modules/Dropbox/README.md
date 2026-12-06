# Dropbox

**Parser:** `DropboxParser` (`ParserName`: `dropbox`)
**Sites:** https://www.dropbox.com/, https://dropbox.com/
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Shared folder, shared file `/scl/fi/...`

## Quirks

- `ParameterizedHtmlParser`: used as a subparser by other parsers (e.g. DotParty). When called as a subparser with a `/scl/fi/` link, returns it immediately with `dl=0` -> `dl=1` and no page load.
- Single files (`/scl/fi/`) are always returned as the `dl=1` direct link.
- Folders: visits each item link in the grid and takes the full-size `<img>` or the `<video><source>`; nested folders are appended to the work list while iterating.
- Filenames come from the last path segment of each item URL.
- Dir name from the breadcrumb (empty when called as a subparser). A deleted-link notice yields an empty rip named `Deleted`.
- Relies on hashed CSS class names (`_sl-grid-body_6yqpe_26`, `_fullSizeImg_1anuf_16`) that may break when Dropbox redeploys.
