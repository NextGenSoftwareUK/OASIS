# Isolated OPORTAL startup timing

[Run 46297090947](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46297090947) used a fresh isolated Chrome context, shipping WEB4 and portal `cdb398afbd`.

| Phase | Milliseconds |
| --- | ---: |
| Navigate to DOM ready | 3448 |
| Submit sign-in to authentication response | 540 |
| Authentication response to visible dashboard | 686 |

Document readiness was the longest measured phase. The browser recorded 54 same-origin script requests. This single observation excludes the time between DOM ready and submitting sign-in. It contains no hosted timing or pre-removal comparison and cannot explain the reported 20 to 30 second load.

Artifact 15324264121 (4554 bytes, `sha256:bf5e108e3db480e60050caa14722d704ebd8a81fa037d866b4918b0c81575e85`). All five isolation cleanup checks passed.
