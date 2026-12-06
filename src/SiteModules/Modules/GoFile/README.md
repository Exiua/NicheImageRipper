# GoFile

**Parser:** `GoFileParser` (`ParserName`: `gofile`), a `ParameterizedHtmlParser` (can also be invoked as a subparser with a URL)
**Sites:** https://gofile.io/
**Fetch method:** Browser (Selenium): page scrape plus clicking file "play" buttons to render previews
**Supported pages:** Folder pages (`/d/<id>`), including nested subfolders

## Quirks

- Login required (`RequiresLogin`). Uses the custom site config for `gofile` (`GoFileConfig`: `AccountToken`, `LoginLink`); login navigates to `LoginLink`, waits 10 s, then polls up to 4x for `https://gofile.io/myProfile`. Returns success even if that check fails (only logs a warning); returns false only if the config is missing.
- Sleeps 5 s before parsing and before each nested folder.
- When a folder has more than one file, clicks every play button (JS click fallback; saves `test.png` screenshot on `ElementNotInteractableException`) so `<img>`/`<video>` previews render, then reads their `src`.
- Files with no rendered preview get a hardcoded URL: `https://cold8.gofile.io/download/web/<id>/<filename>`. Preview elements other than `img`/`video` are skipped with a warning.
- Subfolders (`/d/` links) are recursed into and flattened into one list.
- Password-protected folders: URL appended to `password_protected_gofile.txt` in AppData; returns an empty rip named `Password Protected`. Missing folders return an empty rip named `Folder Not Found`.

## Helper files

- `GofileLinkRule`: for `gofile.io` URLs, sets referer `https://gofile.io/`.
- `GoFileLinkInfo`: registers the `gofile` `LinkInfo`.
- `GoFileDownloadStrategy`: delegates to `GenericHttpDownloadStrategy`.
- `GoFileCookieHeaderModifier`: replaces the `Cookie` header with `accountToken=<AccountToken>` (throws if config missing).
- `GoFilePostDownloadValidator`: if a download turns out to be HTML, logs in via the browser (if not already), reloads the URL, waits 5 s, and asks for a retry.
- The three classes above only apply to links whose `LinkInfo` is `GoFileLinkInfo.GoFile`; nothing in this module (parser or link rule) assigns that `LinkInfo`.
