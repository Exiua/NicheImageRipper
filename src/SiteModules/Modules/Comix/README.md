# Comix

**Parser:** `ComixParser` (`ParserName`: `comix`)
**Sites:** https://comix.to/, https://comix.ws/
**Fetch method:** Browser (Selenium) to load the site and pass its check, then JSON API (`/api/v1/...`) called via in-browser `fetch` (`ExecuteAsyncScript`)
**Supported pages:** Title `/title/<id>-<slug>` (all chapters); chapter `/title/<id>-<slug>/<chapterId>-chapter-<label>` (one chapter)

## Quirks

- Turnstile/WAF: waits up to 90s for the `waf_pass` cookie when the browser lands on `/@waf/challenge`; on a `captcha_required` API refusal it deletes the cookie and forces the challenge again. Headless Firefox may fail it.
- API requests must be signed (`_` query param) and some response bodies are encrypted (`x-enc: 2`). The key is read at runtime from the site's `apicore` JS module (`kid` + 1088-byte material); signing/decryption is done in C# (`ComixSiteKey`, `Sha256Compression` = SHA-256 resumable from HMAC inner/outer states).
- Key is re-read on `key_retired`/`invalid_token` refusals and when the `x-build-id` header reports a newer build (once per build). 502s retry once after 5s. Each failure type retries only once.
- API calls are paced to ~1-2/s with jitter (500-1000 ms).
- Endpoints: `manga/<id>`, `manga/<id>/chapters` (paged, 100/page), `chapters/<chapterId>`.
- Pages are named `<chapterLabel>-<page><ext>` so chapters sort together in one folder. Dir name is the manga title (falls back to the id).
- Updatable (`IUpdatableHtmlParser`): default `NewItemsOnly` fetches only chapters not ripped before; `FullDiff` refetches all. Item keys are `chapter:<id>/<pageIndex>` since image URLs move between CDN hosts.
- `ComixChapterSelector`: when several uploads of a chapter exist, picks one per chapter slot. Already-ripped uploads win; otherwise preference is official upload, official group, same group as previous chapter, group with widest coverage, votes, newest. Same-number uploads from one uploader are split by volume (labels like `3-12.5`, `0_2`).
- Settings (`ComixSettings`, `ICustomSettingsHtmlParser`): per-series allowed scanlation groups (by name or numeric id; matches uploader name when no group) and a fallback (`AnyGroup` or `Skip`) when no allowed group has a chapter.
- `Models/`: API DTOs (manga, chapters, pages, refusal, encrypted body).
- Work in progress: `ComixChapterSelector.cs` and `ComixSettings.cs` are uncommitted at time of writing.
