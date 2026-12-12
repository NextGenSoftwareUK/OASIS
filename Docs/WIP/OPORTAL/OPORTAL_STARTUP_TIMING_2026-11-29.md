# Isolated OPORTAL startup timing

[Run 46297090947](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46297090947) used a fresh isolated Chrome context, shipping WEB4 and portal `cdb398afbd`.

| Phase | Milliseconds |
| --- | ---: |
| Navigate to DOM ready | 3448 |
| Submit sign-in to authentication response | 540 |
| Authentication response to visible dashboard | 686 |

Document readiness was the longest measured phase. The browser recorded 54 same-origin script requests. This single observation excludes the time between DOM ready and submitting sign-in. It contains no hosted timing or pre-removal comparison and cannot explain the reported 20 to 30 second load.

Artifact 15324264121 (4554 bytes, `sha256:bf5e108e3db480e60050caa14722d704ebd8a81fa037d866b4918b0c81575e85`). All five isolation cleanup checks passed.

## jQuery after the portal shell

[Run 46297548510](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46297548510) used the same shipping WEB4 image and verifier, with portal `c956fbb1cb`. Sign-in and dashboard checks passed. It observed 509 ms to DOM ready, 810 ms to the authentication response, and 205 ms from that response to a visible dashboard. Local script count stayed at 54. These single samples do not establish a causal speedup or describe hosted latency.

Artifact 15324583803 (4507 bytes, `sha256:041eb0f0c2f4f56ab34141490096af281f27c6918e8c783d40aa8e8eaa79031b`). All five cleanup checks passed.
