# Isolated WEB6 Holonic Braid and Memory — 4 December 2026

The shipping OPORTAL client at 6efba6bcc69269fb556b04f33dd233be8191cc45 signed in through isolated WEB4 image sha256:2b64988aade9e22b5ac981bf78c3d2527697a7f292f05a37242bf0fa4b28023e. Both runs started WEB6 CI image sha256:6d411aaef213d6cea6e21c26f1a2c145977c5d5852ba4c97b3bc89f5d80d382d with owned MongoDB on an internal network.

| Flow | Browser and readback evidence |
| --- | --- |
| [Braid](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47475655117) | Opened the Braid tab, entered the task, Mermaid diagram and author, and saved once. The browser cleared both fields and loaded the graph through an independent API GET. The real response matched the saved identity, version, diagram and author. The browser restored the fields and close returned to the portal. |
| [Memory](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47475927662) | Opened the Memory tab and refreshed the saved Earth holon. Entered an insight, selected its type and recorded it. Authenticated WEB6 keyword search read back the exact stored text, field and tag. The popup displayed the personal holon and close returned to the portal. |

Both runs retained portal-popup-outcomes.json with passed and closePassed set to true and cleanup.json with all five checks true. The outer CI jobs concluded failure when their wrapper required a duplicate proof marker after accepting these browser outcomes. Commit 55401196b2 emits the missing marker. Follow-up runs [Braid](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47476615018) and [Memory](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47476635771) both completed successfully. Their retained artifacts confirm the same immutable WEB6 image, passing browser outcomes, isolated networking, graceful WEB4 exit, and all five cleanup checks.

The shared close button counts once. This receipt covers isolated browser/API work. Hosted and physical-device verification remain open.
