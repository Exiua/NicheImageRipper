# Artstation

**Parser:** `ArtstationParser` (`ParserName`: `artstation`)
**Sites:** https://www.artstation.com/
**Fetch method:** Browser (Selenium) to load the profile page, then JSON API (`/users/<username>/projects.json?page=N`, `/projects/<id>.json`) via rate-limited HttpClient
**Supported pages:** User profile (`https://www.artstation.com/<username>`)

## Quirks

- Marked `// TODO: Fix this` in source. Does **not** implement `IHtmlParser`, so `HtmlParserFactory` will not discover it; the module is effectively disabled.
- Parses user id/name out of an inline `quick.json` cache script by string slicing (fragile; the extracted values are unused).
- Pages through all projects (100ms sleep between pages), then fetches each project's JSON; one retry after 5s on `HttpRequestException`.
- Asset URLs are upgraded from `/large/` to `/4k/`.
- Dir name is the `h1.artist-name` text.
