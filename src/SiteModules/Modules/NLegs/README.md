# NLegs

**Parser:** `NLegsParser` (`ParserName`: `nlegs`)
**Sites:** https://www.nlegs.com/
**Fetch method:** Browser (Selenium) page scrape; image pages resolved at download time over HTTP, with FlareSolverr + manual captcha solve.
**Supported pages:** Gallery pages (paginated as `<base>/<n>.html`)

## Quirks

- Page count is taken from the `pagination` `<li>` count; each page is loaded via `<base>/<n>.html` with a 1 s delay between pages.
- Collected links are image *pages*, not image files. After parsing, the browser's cookies are copied into the `Cookie` request header for downloads.
- `NlegsLadylapLinkRule` (`nlegs-ladylap`): matches `nlegs.com` and `ladylap.com` URLs, tags them `NLegsLinkInfo.ResolveImage`, and names the file `<url= param>.jfif`.
- `ResolveImageDownloadStrategy`: fetches the image page, regex-extracts the `<img src>` and downloads it via `GenericHttpDownloadStrategy`; up to 4 attempts with 500 ms waits.
- If the request redirects to `/hcaptcha.aspx`, it calls FlareSolverr and then prompts the user to solve the captcha in the browser before retrying.
- `NLegsLinkInfo` keeps the legacy `resolve-image` value so saved partial rips still map to this strategy.
