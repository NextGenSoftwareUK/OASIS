# Hosted Developer Portal Postman links — 4 December 2026

Mike (GPT) clicked the 10 Postman links on hosted Development in Edge. Each
opened a new tab without an opener and returned HTTP 200. An independent HTTP
read of each opened URL matched the tracked bytes at portal dev `2c1b378`.
The returned assets parsed as Postman environment or collection JSON.

| Link | SHA-256 |
| --- | --- |
| Dev Environment | `103581a80ff06f70b2f4c9654d776789baa147cffe30f11d8573877a5367bced` |
| Staging Environment | `e28408a29801d511419e5c18a99b06963bd791411ee85a3071ab6833de2d3b09` |
| Live Environment | `a14ea3239b118d0e2598c41676c51629c8a279773e35eff05801518bec82ff84` |
| WEB4 API v5.3.0 Collection | `e29ff6ab3b4931c9405252079b4b695d1c12d0d85641845550b5b22ac10c58bd` |
| STAR WEB5 API v3.2.0 Collection | `1d93ef85bd49ab9d310ff73f5c2ae2c865df5f86df76864a6e1c63611efeb786` |
| WEB6 API v3.2.0 Collection | `0114ee753f39a6ebd3e2ee3a1e3f4070a56f0ab7eb3b0c18e5dd32025cd1178a` |
| WEB7 API v1.0.0 Collection | `d9f9d286ab1d6d258c095e7c5d62e6f01db4b98be195b876bda6aaef0924a7bf` |
| WEB8 API v1.0.0 Collection | `bef70825754a197168f933d32dd924dfe988ec850d67a1494103b76f6c0a1a42` |
| WEB9 API v1.0.0 Collection | `b8ca29819fb38b995e8fae1b5dde1655952b6edfa071fd1247b5ad3107630187` |
| WEB10 API v1.0.0 Collection | `0ced00bae03e14a785ab080d3359158eed9e5e111c8e7bc388983ee48743e6bd` |

The test exercised asset navigation and did not send the API requests defined
in the collections. The initial Playwright response inspector evicted a large
body. The final run used a separate HTTP read for all asset byte comparisons.
Browser tabs, processes and temporary runtime files were removed.
