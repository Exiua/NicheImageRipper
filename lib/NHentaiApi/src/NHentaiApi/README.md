# NHentaiApi

A C# client for the [nhentai](https://nhentai.net/) v2 API ([docs](https://nhentai.net/api/v2/docs)), intended for
the nhentai parser.

## What's Implemented

Every endpoint that works with an API key or without authentication:

- **General**: API info, CDN servers, site config and announcement
- **Galleries**: newest, by tag, popular, random, details (with optional comments, related, favorite status and tag
  suggestions), related galleries, download URLs (zip, cbz, torrent)
- **Favorites**: check, add, remove, list (with search), random favorite
- **Search**: gallery search with the full query syntax and sort options
- **Tags**: by id, by type, by slug, prefix search
- **Comments**: gallery comments and comment count
- **Gallery tag suggestions**: per gallery, the cross-gallery backlog, newly created tags
- **Taxonomy suggestions**: pending and resolved listings with filters, stats, details, comments, examples, edit
  history, link services
- **Users**: the current user, public profiles, blacklist (read and update)

Endpoints that only accept a logged-in user token (login and registration, posting comments, voting, account
management, moderation) aren't implemented, since this client authenticates with an API key.

```csharp
using var client = new NHentaiClient(apiKey);
var response = await client.GetGalleryAsync(123456, GalleryIncludes.Related);
if (response.IsSuccess)
{
    Console.WriteLine(response.Data!.Title?.Pretty);
}
else if (response.IsRateLimited)
{
    await Task.Delay(response.RetryAfter ?? TimeSpan.FromMinutes(1));
}
```

Every method returns a `GetResponse<T>` instead of throwing on HTTP or deserialization failures. The API key is
optional: without one only public endpoints work, at lower rate limits. The API asks for a descriptive `User-Agent`,
which can be passed to the constructor.

## Rate Limiting

Each endpoint is paced to the limits documented in its "Rate limits" section of the API docs, using the API-key tier
when a key is set (e.g. gallery details: 20/min anonymous, 45/min with a key). The budgets are shared by every client
in the process, since nhentai counts them per IP and per key owner, so methods may wait before sending.

On a `429` the client waits out the response's `Retry-After` (nhentai sends one; without it, it backs off
exponentially from 10 seconds), pausing that endpoint for every caller, then retries. After `maxRateLimitRetries`
retries (3 by default) it returns a `RateLimited` response with `RetryAfter` set. No wait is longer than 5 minutes.

The CDN that serves page images isn't covered here. The nhentai parser paces it with a domain rate limit rule.

## Usage

The nhentai parser uses this client to get a gallery's pages, building image URLs from `GetCdnConfigAsync`'s servers
and each page's `path`, as the docs require.
