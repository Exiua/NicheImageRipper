# Imgur

**Parser:** `ImgurParser` (`ParserName`: `imgur`)
**Sites:** https://imgur.com/
**Fetch method:** JSON API (`https://api.imgur.com/3/album/<hash>`) via HttpClient
**Supported pages:** Albums

## Quirks

- Requires an Imgur API Client ID set as the `imgur` site key in config; throws `RipperCredentialException` if missing or if the API returns 403.
- Album hash is taken from `CurrentUrl.Split("/")[5]` (6th segment). For a plain `https://imgur.com/a/<hash>` URL that index is out of range (the hash is at index 4), so this may only work for longer URL shapes.
- Dir name is the album title.
