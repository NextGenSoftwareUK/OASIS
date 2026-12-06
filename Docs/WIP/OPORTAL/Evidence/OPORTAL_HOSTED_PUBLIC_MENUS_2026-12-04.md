# Hosted public popup menu navigation — 4 December 2026

Mike (GPT) clicked five public popup entries in each of the two shipping menu
layouts in Edge. The browser checked the exact popup and URL, then pressed
Escape and confirmed that the popup closed and the portal home URL returned.
Each combination ran on a desktop viewport and a touch-enabled phone
viewport. Each fresh context loaded the intended menu fragment over HTTP.

| Entry | Expected route | Old desktop | Old phone | New desktop | New phone |
| --- | --- | --- | --- | --- | --- |
| Map | /map | Pass | Pass | Pass | Pass |
| Data | /data | Pass | Pass | Pass | Pass |
| API Health | /provider-health | Pass | Pass | Pass | Pass |
| ONET | /onet | Pass | Pass | Pass | Pass |
| Developer Portal | /developer | Pass | Pass | Pass | Pass |

All 20 browser combinations passed. Ten menu entries earn inventory credit
because each viewport exercises the same action. The phone checks used an
emulated viewport. API calls were blocked, so API output and physical
devices receive no credit from these checks.
