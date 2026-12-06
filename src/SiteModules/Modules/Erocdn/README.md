# Erocdn

No parser. Provides `ErocdnLinkRule` (`RuleName`: `erocdn`), an `ISiteLinkRule` for media URLs from other parsers.

- Matches any URL containing `erocdn.co`.
- Default download method.
- Filename is the second-to-last path segment plus the extension of the last segment (`.../<name>/<file>.<ext>` -> `<name>.<ext>`).
