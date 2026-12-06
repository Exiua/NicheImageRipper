# CgCosplay

**Parser:** `CgCosplayParser` (`ParserName`: `cgcosplay`)
**Sites:** https://cgcosplay.org/
**Fetch method:** Browser (Selenium) page scrape with lazy-load scrolling; network capture for VK videos
**Supported pages:** Post page (images in `div#gallery-1`, videos under `main#main`)

## Quirks

- Lazy loads by scrolling in 1250px increments before scraping.
- Embedded `<iframe>`/`<video>` sources under `main#main` are handled by host:
  - `cgcosplay.org`: added directly.
  - `vk.com`: navigates the browser to the embed, clicks the play button (`div.videoplayer_thumb`) unless the URL already has `autoplay=1`, and captures the MPEG-DASH manifest (`application/dash+xml`) via `VkVideoCapturer` (`ConfigureNetworkCapture`). One capturer is created and reused.
  - `youtube.com`: added as-is.
  - `late-anxiety.com`: suppressed as spam.
  - Anything else: logged as unhandled and skipped.
- The VK play-button and capture loops retry every second with no timeout; they can hang if the player never appears or no manifest is captured.
- `VkVideoCapturer.cs`: `PlaylistCapturer` that keys captured manifests by the `id=` query param.
