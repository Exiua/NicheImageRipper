# IframeMediaDelivery

No parser class. Download support for Bunny Stream (`iframe.mediadelivery.net`) DRM video embeds, used by other parsers that emit such links (e.g. Porn3dx).

**Fetch method:** HTTP (HttpClient) DRM handshake, then `yt-dlp` external process for the actual download

## Files

- `IframeMediaDeliveryLinkRule.cs` - `ISiteLinkRule` (`iframe-mediadelivery`) matching any URL containing `iframe.mediadelivery.net`. Expects the form `<url>{...}<referer>`; tags the link with `IframeMedia` link info and names the file `<last path segment>.mp4`.
- `IframeMediaDeliveryLinkInfo.cs` - registers the `iframe-media` link info (value kept from the old built-in so saved partial rips still resolve).
- `IframeMediaDownloadStrategy.cs` - `IFileDownloadStrategy` for `iframe-media` links; runs `BunnyVideoDrm` up to 4 times (retries only on `UnauthorizedAccessException`), then deletes files matching `.*` in the output folder.
- `BunnyVideoDrm.cs` - C# port of the `bunny-cdn-drm-video-dl` Python script: fetches the embed page, extracts server id / contextId / secret, sends ping/activate requests (MD5-signed), picks the highest resolution from `playlist.drm`, then invokes `yt-dlp` with infinite retries.

## Quirks

- Requires `yt-dlp` on `PATH`.
- Uses its own static `HttpClient` with a hardcoded Chrome 107 / Linux user agent; requests are synchronous.
- The strategy passes `link.Url` as BunnyVideoDrm's `referer` and `link.Referer` as its `embedUrl`, which looks reversed relative to how the link rule populates them; verify before relying on it.
