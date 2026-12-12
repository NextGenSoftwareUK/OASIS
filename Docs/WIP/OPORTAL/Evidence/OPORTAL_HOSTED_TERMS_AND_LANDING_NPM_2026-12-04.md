# Hosted Terms and landing npm links — 4 December 2026

Fresh Edge sessions used dev.oportal.oasisomniverse.one. Business API requests and service workers were blocked.

| Control | Browser result |
| --- | --- |
| Open TermsOfService.html | HTTP 200 and the Terms of Service heading appeared. |
| Back to portal | Clicked the visible link to /, which returned HTTP 200 and rendered the OPORTAL landing page. |
| Return to portal | Clicked the second visible link to /index.html, which returned HTTP 200 and rendered the landing page. |
| Terms of Service from Signup | Clicked from the hosted Signup popup. The Terms page opened in a new tab without an opener. Signup stayed visible. |

All seven landing npm links opened the intended package paths in new tabs without an opener. The npm website returned HTTP 403 with its Cloudflare challenge header. The official npm registry independently returned the exact package name and latest version with HTTP 200 for all seven. Package-page rendering remains unverified.

| Package under @oasisomniverse | Registry latest |
| --- | --- |
| web4-api | 2.0.17 |
| web5-api | 1.0.6 |
| web6-api | 2.1.2 |
| web7-api | 1.0.5 |
| web8-api | 1.0.5 |
| web9-api | 1.0.5 |
| web10-api | 1.0.5 |
