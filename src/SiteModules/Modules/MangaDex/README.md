# MangaDex

**Parser:** `MangaDexParser` (`ParserName`: `mangadex`)
**Sites:** https://mangadex.org/
**Fetch method:** JSON API via `MangaDexLibrary` (`MangaDexClient`); MangaDex@Home servers for images.
**Supported pages:** Manga title page (`/title/<id>`); the whole series is ripped.

## Quirks

- Implements `ICustomSettingsHtmlParser` with `MangaDexConfig` (`Language`, default `en`), read from the `mangadex` site config's Custom JSON. Invalid config falls back to defaults.
- Only chapters in the configured language are downloaded; for each chapter it tries the main id then the `Others` ids until one matches. Missing translations are logged as warnings.
- Dir name: title in the configured language, then English, then any title (main titles before alt titles).
- 250 ms delay per chapter request; @Home server lookup retried up to 4 times (1 s apart).
- Filenames: `<chapter>-<page>.<ext>` or `<volume>-<chapter>-<page>.<ext>` when a volume is set.
- API returns newest first; chapter order is reversed so output is oldest first.
- Does not set `RequiresNavigation => false`, so the browser still loads the page even though it is unused.
