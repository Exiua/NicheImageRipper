# Google

**Parser:** `GoogleParser` (`ParserName`: `google`), a `ParameterizedHtmlParser`
**Sites:** https://drive.google.com/
**Fetch method:** Google Drive API v3 (OAuth). `RequiresNavigation => false`; the browser is not used.
**Supported pages:** File links (`/file/d/<id>/...`, `/d/<id>/...`), folder links (`.../<id>`), `open?id=<id>` / `folderview?id=<id>`

## Quirks

- The parser just returns the given URL with an empty dir name; the real work happens in `GDriveLinkRule` (`IExpandingSiteLinkRule`), which expands any `drive.google.com` URL during `RipInfo` construction. Drive links found by other parsers are expanded the same way.
- Auth (`GoogleAuth`): reads `client_secrets.json` from AppData, read-only Drive scope, tokens cached in `GDriveCredentialCache`; first use may prompt an interactive Google sign-in. The Drive client is cached and reused.
- Folders are recursed; files keep their subfolder paths inside the gallery (`FilenameCleaning.PreserveSubdirectories`).
- Expired/revoked refresh token (`invalid_grant`): drops the cached client and re-authorizes once. 404: logs a warning and yields no files.
- `GDriveLinkRule.Resolve` throws: GDrive URLs must go through expansion.

## Helper files

- `GDriveHelper`: auth caching, ID extraction, folder listing (100 per page), `FileLink` creation with `GDriveLinkInfo.GDrive`.
- `GDriveDownloadStrategy`: downloads by file ID via the Drive API to `<path>.part`, moving into place only on success.
- `GDriveLinkInfo`: registers the `gdrive` `LinkInfo`.
