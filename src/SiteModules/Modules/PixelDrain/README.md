# PixelDrain

**Parser:** `PixelDrainParser` (`ParserName`: `pixeldrain`)
**Sites:** https://pixeldrain.com/
**Fetch method:** JSON API (`/api/list/<id>`, `/api/file/<id>/info`). `RequiresNavigation => false`, so no browser load.
**Supported pages:** List `/l/<id>`, single file `/u/<id>`. Any other URL throws.

## Quirks

- Derives from `ParameterizedHtmlParser` and uses `GivenUrl`.
- Requires an API key (`Key` in the site config). Both the parser and the download strategy throw if it is missing.
- Links store the file ID, not a URL. `PixelDrainDownloadStrategy` (link info `pixeldrain`) downloads `https://pixeldrain.com/api/file/<id>` with HTTP Basic auth (`:<apiKey>`).
- Directory name is the list title, or the file ID for single files. Filenames come from the API.
