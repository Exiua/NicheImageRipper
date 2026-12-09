# Mega

**Parser:** `MegaParser` (`ParserName`: `mega`)
**Sites:** https://mega.nz/ (link parsing also accepts `mega.co.nz`)
**Fetch method:** MEGA SDK (native library via `MegaSdk`); no browser (`RequiresNavigation => false`).
**Supported pages:** File links, folder links, subfolder/file-in-folder links, and legacy `#!`/`#F!` links.

## Quirks

- Requires the MEGA SDK native library; throws `FeatureNotAvailableException` otherwise.
- Derives from `ParameterizedHtmlParser`. When called as a subparser, a dead link (not found/expired/blocked) returns an empty result instead of failing the parent rip.
- Dir name: folder name, or file name without extension for file links.
- Folders are expanded to one link per file, keeping subfolder paths as filenames (`sub/file.jpg`).
- Updatable (`IUpdatableHtmlParser`): defaults to `FullDiff` (also supports `NewItemsOnly`). Files in a folder are keyed by their MEGA handle, so moved/renamed files aren't downloaded again; re-uploaded files get a new handle and are treated as new.
- Optional login from the `mega` site config is used for the shared download client (account transfer quota); otherwise anonymous.
- Helpers:
  - `MegaLink`: parses current and legacy link formats.
  - `MegaLinkRule` (`IExpandingSiteLinkRule`): expands Mega links found anywhere, including on other sites' pages; on failure keeps the link unexpanded.
  - `MegaDownloadStrategy`: downloads `MegaLinkInfo.Mega` links; retries transient errors up to 4 times with exponential backoff (5 s base); maps quota/takedown/not-found errors.
  - `MegaClientProvider`: one shared download client plus an LRU cache of up to 4 folder-link sessions; SDK cache under AppData `MegaSdk/`.
  - `MegaHelper`, `MegaLinkInfo`: expansion/naming helpers and the `mega` link type.
