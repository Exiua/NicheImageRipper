# Nijie

**Parser:** `NijieParser` (`ParserName`: `nijie`)
**Sites:** https://nijie.info/
**Fetch method:** Browser (Selenium) page scrape.
**Supported pages:** Any URL containing a member `id=<n>`; rips that member's illustrations and doujins.

## Quirks

- Login required (`RequiresLogin`): logs in via browser with credentials from the `nijie` site config, passing the age gate if shown. Missing credentials log a warning and login fails.
- Member id taken from the first `id=<digits>` in the URL.
- Paginates `members_illust.php?id=<id>`, then visits each post's `view_popup.php`; collects all images, or the video if a post has none. Doujins come from `members_dojin.php?id=<id>`.
- 500 ms delay per page load; failed popup parses retry up to 4 times with a 5 s wait.
- Image srcs are protocol-relative and prefixed with the protocol.
- Updatable (`IUpdatableHtmlParser`): default `NewItemsOnly` skips loading the popup of posts ripped before and stops paging illustrations after a page of only known posts; `FullDiff` loads every post. Item keys are `post:<id>/<index>`. Posts are listed newest first, so new items (illustrations and doujins together) are placed at the start.
