# Booru

Shared JSON-API ripper for booru-style sites. All parsers derive from abstract `BooruParser`, which takes the `tags=` query from the URL, pages through the site's post API with a rate-limited HttpClient until a page returns fewer than `limit` results, and collects each post's file URL. Dir name is `[<SiteName>] <tags>` (`+` and `tags=` removed).

Common quirks:

- Only tag-search URLs are supported; a URL without `tags=` throws "Failed to extract tags from URL".
- If the first API request returns a non-success status, it is retried through FlareSolverr and the JSON array is sliced out of the returned HTML. Later pages have no fallback.
- Credentials come from the site's configured login: username = user id/login, password = API key.
- Per-page delay: 250ms (E621: 520ms).
- Updatable (`IUpdatableHtmlParser`, on `BooruParser`, so every parser here including `AllBooruParser`): default `NewItemsOnly` stops paging after a page whose posts were all ripped before; `FullDiff` lists every post. Item keys are `<booru>:<postId>` (e.g. `danbooru:123`). Searches list newest first, so new items are placed at the start. Older posts that gain the searched tags after a rip sit behind the stopping point, so only `FullDiff` finds them. Tags with `order:`/`sort:` never stop early, as their results aren't newest first.

## Danbooru

**Parser:** `DanbooruParser` (`ParserName`: `danbooru`)
**Sites:** https://danbooru.donmai.us/ (any `danbooru.*` host normalized)
**Fetch method:** JSON API `https://danbooru.donmai.us/posts.json`
**Supported pages:** Tag search

### Quirks

- Implements `ISubdomainSignificantHtmlParser` (3 significant domain labels) and `INormalizingHtmlParser`.
- Login optional; sent as `login=`/`api_key=`. Sends `User-Agent: NicheImageRipper` (also enforced for all `donmai.us` downloads by `DonmaiUserAgentRule`). 200 posts/page.

## Gelbooru

**Parser:** `GelbooruParser` (`ParserName`: `gelbooru`)
**Sites:** https://gelbooru.com/ (any `gelbooru.*` host normalized)
**Fetch method:** JSON API `https://gelbooru.com/index.php?page=dapi&s=post&q=index&json=1`
**Supported pages:** Tag search

### Quirks

- **API key required** (`user_id` + `api_key`); throws `ApiKeyRequired` otherwise. 100 posts/page, `pid` starts at 0; missing `post` array is treated as empty.

## Rule34

**Parser:** `Rule34Parser` (`ParserName`: `rule34`)
**Sites:** https://rule34.xxx/ (any `rule34.*` host normalized)
**Fetch method:** JSON API `https://api.rule34.xxx/index.php?page=dapi&s=post&q=index&json=1`
**Supported pages:** Tag search

### Quirks

- **API key required** (`user_id` + `api_key`); throws `ApiKeyRequired` otherwise. 1000 posts/page, `pid` starts at 0.

## Yande.re

**Parser:** `YandeParser` (`ParserName`: `yande`)
**Sites:** https://yande.re/
**Fetch method:** JSON API `https://yande.re/post.json`
**Supported pages:** Tag search

### Quirks

- No authentication (TODO in code; signups disabled). Uses the configured browser User-Agent. 100 posts/page.
- `YandeReLinkRule`: download filename is the last URL segment with `yande.re` removed and `%20` replaced by `-`.

## E621

**Parser:** `E621Parser` (`ParserName`: `e621`)
**Sites:** https://e621.net/
**Fetch method:** JSON API `https://e621.net/posts.json`
**Supported pages:** Tag search

### Quirks

- Login optional (`login=`/`api_key=`). `User-Agent: NicheImageRipper`, 320 posts/page, URL read from `posts[].file.url`.
- Declares `NormalizationPatterns`/`NormalizeUrl` but does not implement `INormalizingHtmlParser`, so its URLs are likely not normalized.

## All boorus

**Parser:** `AllBooruParser` (`ParserName`: `booru`)
**Sites:** `https://booru.com/` (pseudo-site; `booru.com` and `*.booru.com` normalized)
**Fetch method:** JSON API (runs every booru above); `RequiresNavigation => false`
**Supported pages:** `https://booru.com/post?tags=...`

### Quirks

- Searches all five boorus for the same tags into one dir `[Booru] <tags>`, setting each link's referer to that booru's origin.
- Gelbooru/Rule34 throw without API keys and the exception is not caught per-booru, so missing keys likely abort the whole search.
- `BooruInputExpander`: queue input `booru <tags...> [booru search URLs...]` expands into `https://booru.com/post?tags=...` searches; plain words are grouped into one search, each URL with `tags=` becomes its own.

## Helper files

- `Booru.cs`: `Booru` enum and per-site `BooruMetadata` (endpoints, page params, limits, headers, credential handling).
- `BooruUrlNormalization.cs`: canonicalizes search URLs to `<base>?tags=...` (Gelbooru/Rule34: `?page=post&s=list&tags=...`).
- `DonmaiUserAgentRule.cs`, `YandeReLinkRule.cs`, `BooruInputExpander.cs`: see above.
