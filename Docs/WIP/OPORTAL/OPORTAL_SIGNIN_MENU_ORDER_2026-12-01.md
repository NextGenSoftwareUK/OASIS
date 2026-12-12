# OPORTAL sign-in and side menu startup

[Isolated browser run 46554995863](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46554995863) used portal aa24b76c and verifier 71e17715. The browser requested the real side-menu fragment once and held its response. The login form mounted and WEB4 authenticated the owned avatar while the menu was absent. Releasing the response allowed the menu and dashboard to render. Artifact 15443216495 confirmed all five cleanup checks.

This isolated run measured 354 ms to DOM readiness, 943 ms from submit to the authentication response, and 247 ms from that response to the dashboard. It observed 54 same-origin script requests. The controlled delay proves sign-in is independent of menu delivery. Hosted timing remains open.
