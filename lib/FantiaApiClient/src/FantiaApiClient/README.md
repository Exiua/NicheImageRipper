# FantiaApiClient

A C# client for [Fantia](https://fantia.jp/)'s web API.

## What's Implemented

- Fetching a single post with its contents (`GetPost`)
- Enumerating every post of a fanclub (`GetPostIds`, `GetPosts`)
- Fanclub details (`GetFanclub`) and the logged-in user's joined fanclubs (`GetJoinedFanclubIds`)
- Product online-viewer summary and pages (`GetProductViewerSummary`, `GetProductViewerPages`)
- Authenticated file downloads for `download_uri` paths (`GetFileAsync`)
- Reading blog bodies (Quill delta) for text and embedded images (`BlogDelta`)

```csharp
using var client = new FantiaClient(sessionId, loginSecureId);
if (FantiaClient.TryParseFanclubId("https://fantia.jp/fanclubs/12345", out var fanclubId))
{
    await foreach (var post in client.GetPosts(fanclubId))
    {
        foreach (var content in post.PostContents ?? [])
        {
            // content.PostContentPhotos, content.DownloadUri, BlogDelta.Parse(content.Comment) ...
        }
    }
}
```

Authenticates with your Fantia `_session_id` and `login_secure_id` cookies, and always sends the
age-confirmation cookie `_f_age_c_1=1`. JSON requests send the page's CSRF token
(`X-CSRF-Token`) and `X-Requested-With: XMLHttpRequest`, as the site does; the token is scraped and cached
automatically. Fanclub post listing is scraped from the HTML post list, since there is no JSON listing endpoint.

Requests are spaced at least `requestInterval` apart (default 1 s). A 429 Too Many Requests is retried up to
`maxRateLimitRetries` times (default 10) after the server's Retry-After, or an exponential backoff from 10 s when it
sends none (Fantia doesn't), capped at `maxBackoff` (default 5 min), so about half an hour in total. Each 429 also
doubles the request interval, up to 10 s; after `speedUpAfter` requests in a row without one (default 50) it is halved
again, back towards `requestInterval`. After that a `FantiaClientException`
with status `TooManyRequests` is thrown.
