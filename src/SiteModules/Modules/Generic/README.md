# Generic

Shared abstract base parsers and a link rule used by other modules. No parser here is registered on its own (no `ParserName`/`SupportedUrls`); subclasses supply those. All bases load the page once via the browser (`Soupify()`, Selenium) and seal `Parse`.

## ClickToEnlargeGalleryParser

**Fetch method:** Browser (Selenium) page scrape
**Used by:** `BustyBloom`, `SexyAPorno`

- Dir name: `alt` of `//img[@title='Click To Enlarge!']`, truncated at the first ` - ` token.
- Images: `<img>` in each `//div[@class='gallery_thumb']`, `tn_` stripped, prefixed with `Protocol`.

## GenericBabesGalleryParser

**Fetch method:** Browser (Selenium) page scrape
**Used by:** `BabesAround`, `BabesBang`, `BabesInPorn`, `ChickTeases`, `DecorativeModels`, `DirtyYoungBitches`, `ErosBerry`, `ExGirlFriendMarket`, `GirlsOfDesire`, `Glam0ur`, `GrabPussy`, `Join2Babes`, `LiveJasminBabes`, `MainBabes`, `Morazzia`, `NightDreamBabe`, `NovoGlam`, `NovoHot`, `Nudity911`, `PBabes`, `PleasureGirl`, `RabbitsFun`, `RedPornBlog`, `RossoPorn`, `SensualGirls`, `SexyBabesArt`, `SexyNakeds`, `SilkenGirl`, `WantedBabes`

- Subclasses override `DirNameXpath` (inner text = dir name) and `ImageContainerXpath` (every `<img>` under each match).
- Image URL = `Protocol` + `src` with `tn_` removed.

## HeaderTitleListGalleryParser

**Fetch method:** Browser (Selenium) page scrape
**Used by:** `FemJoyHunter`, `FtvHunter`, `HegreHunter`, `JoyMiiHub`, `MetArtHunter`, `PMateHunter`, `XArtHunter`

- Dir name: `<h1>` under `//header[@id='top']`.
- Images: `href` of every `<a>` in the `<ul>` whose class contains `list-gallery`, `static` and `css`.

## ListGalleryStaticParser

**Fetch method:** Browser (Selenium) page scrape
**Used by:** `EliteBabes`

- Images: `href` of every `<a>` in `//ul[@class='list-gallery static css has-data']` (exact class match).
- Dir name: `alt` of the first link's `<img>`.

## GenericTubeSitesLinkRule

Link rule `generic-tube-sites` (`PenultimateSegmentLinkRule`): for download URLs on `porndr.com`, `abxxx.com`, `love4porn.com`, `asianviralhub.com`, `hdzog.com`, `privatehomeclips.com`, `x-x-x.tube`, the filename is the penultimate URL path segment. Matching is a plain substring check on the URL. Not referenced directly by any parser.

## ChapterItemKeys

Not a parser. Item keys for updatable manga/comic series parsers (`ApComics`, `MangaDex`, `Manganato`, `MangaPark`, `OmegaScans`, `PornComic`, `PornComics18`, `Toonily`).

- Each page is keyed `chapter:<chapter>/<pageIndex>`, recorded by URL as the parser reads each chapter (`AddChapter`). Comix uses the same format.
- `GetChaptersToSkip` reads the chapters already ripped back out of the update context's known keys (only for `NewItemsOnly`). The chapter part may contain `/`; the page index is after the last one.
- `ChapterFromUrl` uses the chapter URL's path, so keys survive a change of domain.
