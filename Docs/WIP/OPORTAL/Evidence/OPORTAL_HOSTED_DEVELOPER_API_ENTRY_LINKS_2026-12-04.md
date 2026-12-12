# Hosted Developer Portal API entry links — 4 December 2026

Fresh Edge contexts opened the entry links on dev.oportal.oasisomniverse.one. All cases reached HTTP 200 and opened without an opener. The browser allowed public entry documents and Swagger assets only. No business operation or agent prompt was sent.

| Developer Portal link | Actual published destination | Rendered operations |
| --- | --- | ---: |
| WEB 4 OASIS API LIVE | [Swagger](https://api.web4.oasisomniverse.one/swagger/index.html) | 856 |
| WEB 4 OASIS API DEV | [Swagger](https://dev.api.web4.oasisomniverse.one/swagger/index.html) | 856 |
| WEB 5 STAR API LIVE | [Swagger](https://api.starnet.oasisomniverse.one/swagger/index.html) | 640 |
| WEB 5 STAR API DEV | [Swagger](https://dev.api.starnet.oasisomniverse.one/swagger/index.html) | 640 |
| WEB 7 API LIVE | [Swagger](https://api.web7.oasisomniverse.one/swagger/index.html) | 9 |
| WEB 7 OASIS API DEV | [Swagger](https://dev.api.web7.oasisomniverse.one/swagger/index.html) | 9 |
| WEB 8 API LIVE | [Swagger](https://api.web8.oasisomniverse.one/swagger/index.html) | 10 |
| WEB 8 OASIS API DEV | [Swagger](https://dev.api.web8.oasisomniverse.one/swagger/index.html) | 10 |
| WEB 9 API LIVE | [Swagger](https://api.web9.oasisomniverse.one/swagger/index.html) | 3 |
| WEB 9 OASIS API DEV | [Swagger](https://dev.api.web9.oasisomniverse.one/swagger/index.html) | 3 |
| WEB 10 API LIVE | [Swagger](https://api.web10.oasisomniverse.one/swagger/index.html) | 3 |
| WEB 10 OASIS API DEV | [Swagger](https://dev.api.web10.oasisomniverse.one/swagger/index.html) | 3 |
| WEB 6 AI API LIVE | [Swagger](https://api.web6.oasisomniverse.one/swagger/index.html) | 116 |
| WEB 6 OASIS API DEV | [Swagger](https://dev.api.web6.oasisomniverse.one/swagger/index.html) | 116 |

The two WEB6 links initially opened the agent demo instead of Swagger. Both direct Swagger paths returned HTTP 200 and rendered their published schema with 116 operations. Portal dev 994dd0c corrects both hrefs and updates the fragment and loader cache keys. Edge served the changed portal source locally and clicked both links through to the real references. Fresh hosted Edge sessions then clicked both corrected links from dev.oportal.oasisomniverse.one. Each served the same public schema with HTTP 200, rendered 116 operations and opened without an opener. The Developer Portal focus and cache-key test passed.
