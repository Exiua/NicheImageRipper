# Cosblay

**Parser:** `CosblayParser` (`ParserName`: `cosblay`)
**Sites:** https://cosblay.com/, https://en.cosblay.com/
**Fetch method:** Browser (Selenium) page scrape with lazy-load scrolling
**Supported pages:** Post page (`div.entry-content/p`)

## Quirks

- Lazy loads (1250px scroll increments, 250 ms delay) on every page.
- Paginated posts: follows the "Next" link in `div.pgntn-page-pagination-block` until none remains.
- Uses the `<img>` `src`, falling back to the parent anchor's `href` when `src` is missing.
- A page with no images ends the loop if it has no next button, otherwise throws "Images not found".
