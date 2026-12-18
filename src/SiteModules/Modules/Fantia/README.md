# Fantia

**Parser:** `FantiaParser` (`ParserName`: `fantia`)
**Sites:** https://fantia.jp/
**Fetch method:** JSON API via the in-repo `FantiaApiClient` library (`https://fantia.jp/api/v1/posts/{id}`); the fanclub's post list is scraped from `/fanclubs/{id}/posts`
**Supported pages:** Fanclub (`/fanclubs/{id}`, every post), single post (`/posts/{id}`)

## Quirks

- Requires the `_session_id` cookie in the site config (`Cookies`); throws `MissingCookieException` otherwise. `login_secure_id` is optional. Entries can be bare values (first `_session_id`, second `login_secure_id`) or `name=value` pairs, including a pasted cookie header. The age-check cookie `_f_age_c_1=1` is always sent.
- The cookies are also set as the rip's `Cookie` request header, since file contents (videos etc.) download from `https://fantia.jp/posts/{post}/download/{content}`, which needs the login.
- Only contents visible to the logged-in user's plan are ripped. Photo galleries use the original image, file contents keep their uploaded filename, blog posts contribute their embedded images, and embeds are written to `urls.txt`. Text and product contents are skipped.
- Directory name is the fanclub name (falling back to `fantia_<id>`); a single post adds ` - <post title>`.
- Each post costs one API request, as the post list page has no JSON equivalent. Requests start `RequestIntervalSeconds` apart (a site setting, default 1 s). Each 429 Too Many Requests doubles the gap (up to 10 s), and every 50 requests in a row without one halve it again, back to the setting. A 429 is retried up to 10 times after a 10 s backoff that doubles each retry, capped by the site's max backoff setting (`GetMaxBackoff`), which is about half an hour in total with a 5 minute cap. Posts from other fanclubs linked on the list page are skipped.
- Updatable (`IUpdatableHtmlParser`): default `NewItemsOnly` stops at the first post whose files were all ripped before; `FullDiff` refetches all posts. Item keys are `photo:<id>`, `content:<id>`, `blog:<url without query>` and `embed:<id>`, as photo URLs are signed and expire. Posts are listed newest first, so new items are placed at the start.
