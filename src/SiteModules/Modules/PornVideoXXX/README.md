# PornVideoXXX

**Parser:** `PornVideoXXXParser` (no `ParserName` / `SupportedUrls`; does not implement `IHtmlParser`)
**Sites:** porn-video-xxx.com (per doc comment only)
**Fetch method:** Browser (Selenium) page scrape
**Supported pages:** Video/blog post page

## Quirks

- Not registered as a site parser (no `IHtmlParser`, `ParserName` or `SupportedUrls`), so it is never selected for a URL. Effectively dead.
- If it were used, it would take the title from `h1.blog-info--title` and every `<video><source src>`.
