# Documentation audit, 4 December 2026 (Docs Auditor (Claude))

## Fixed (Development / master)
| Change | Development | master |
|---|---|---|
| MCP tools 508 -> 531, COSMIC 238 provider projects | 0a1b5ef | 6db264e |
| 175 broken links in Docs and Docs/Devs | 9199452 | 19f945b |
| README milestone dates (2011 / 2018 / 2019 / Oct 2020 / May 2022) | f3620ea | b85766a |
| MCP_TOOL_CATALOG regenerated (531), STAR_CLI_SessionHandoff.md written, dead oasisweb4.one downloads replaced with npm/NuGet, OGames README links, OQuake2 credits file | 6cc1366 | c45c14a |
| Subquery README dead evidence link removed | d69e473 | 9f312a5 |
| DNA reference quota/karma sections match SubscriptionUsagePolicyProvider.cs | 93fc7db | da095ef |
| WEB6 REST surface 123 endpoints / 44 controllers (was 56/14); leftover MCP counts | 7cf31f4 | aa98488 |
| WEB6 submodule: 531 tools, 238 providers | 16e3db2 | ab910f1 (main) |
| OASISLearnWebsite: 123 WEB6 endpoints | n/a | a0d2374 (main) |

## Checked, no change needed
Secrets in Docs; WEB6 quota docs; OASISDocsWebsite figures; core submodule READMEs; API surface sync (check_api_surface_sync.py: no gaps).

## Open
- GitBook stale (still mirrors max-build2): ACTIONS-FOR-DAVID entry.
- lumina-j5-bootstrap licence wording: ACTIONS-FOR-DAVID entry.
- Vendored OpenZeppelin and Archived/ READMEs keep upstream links (third-party/archived, left as is).
