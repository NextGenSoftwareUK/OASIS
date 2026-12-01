# OPORTAL roadmap

Updated 2026-12-01. Product changes land in OPORTAL dev. This checklist summarizes the order of work. [Current evidence](CURRENT_STATUS.md), [active claims](https://github.com/NextGenSoftwareUK/OASIS/blob/claims/Docs/WIP/Release%20and%20Status/WORK-CLAIMS.md) and [owner actions](../Release%20and%20Status/ACTIONS-FOR-DAVID.md) remain authoritative for their details.

## Agent handoff

- Read this checklist for priority and the current evidence for reproducible receipts. Check the [live claims ledger](https://github.com/NextGenSoftwareUK/OASIS/blob/claims/Docs/WIP/Release%20and%20Status/WORK-CLAIMS.md) before starting. Claim an unowned item or coordinate explicitly with its existing owner. Add your session, exact branch and run in the same row so Codex and Claude can work in parallel.
- Use OPORTAL dev for portal product changes and a scoped OASIS task branch for verification. Check existing worktree ownership before edits and keep the shared checkouts intact. Reuse accepted evidence and exercise only the changed journey.
- Keep isolated, hosted and device results distinct. Use the actual APIs and shipping clients in owned fixtures. Preserve paused shared workers, avoid shared Atlas diagnostics and do not initiate real payments.
- Record verified progress and cleanup in the evidence files, and keep requests requiring David in the single owner-actions document.

## 1. Subscriptions and billing

- [x] Isolated browser evidence for current plan and usage summary readiness, order history, free activation, overage opt-out and checkout recovery. See current evidence for the verified cases and their limits.
- [x] Checkout return now verifies the purchased plan and the checkout session reported by WEB4. OPORTAL dev [plan fix](https://github.com/NextGenSoftwareUK/OPORTAL-JS/commit/3c6a5ddf6d42eaa7aa0d3d02689cddc504c5e3e1) passed [Portal checks 46569828229](https://github.com/NextGenSoftwareUK/OPORTAL-JS/actions/runs/46569828229). [Session fix](https://github.com/NextGenSoftwareUK/OPORTAL-JS/commit/695947ebc1c92e2900111e03c70ab6c85ad43a0b) passed the local configuration and privacy suites, including a response for an expired session other than the one in the return link. [Portal checks 46570657253](https://github.com/NextGenSoftwareUK/OPORTAL-JS/actions/runs/46570657253) and the Android/iOS workflow passed on the same session fix.
- [x] Manage billing ignores a delayed redirect after closing, switching tabs or replacing the originating My Subscriptions controls. The active view still redirects after same-avatar renewal. The targeted regression and both subscription suites passed locally at [3fa14f81](https://github.com/NextGenSoftwareUK/OPORTAL-JS/commit/3fa14f818806b3a1bb87ac24a505c4af05189922). [Portal checks](https://github.com/NextGenSoftwareUK/OPORTAL-JS/actions/runs/46580558029).
- [ ] Confirm hosted WEB4 catalogue and price availability, paid checkout and return, billing portal and invoice lifecycle under the authorized Stripe test-mode configuration. Use no real funds.
- [ ] Verify hosted subscription administration, publication and account-scoped views where the release gates require it.

## 2. Portal screens, popups and integrations

- [x] Isolated browser evidence for representative owned account/data journeys, catalogue navigation, exact STARNET Launcher and dependency map links, and HyperDrive preferences, storage and delivery history. See current evidence for the individual receipts.
- [x] Messaging now clears the previous avatar’s state on replacement and unlocks the older-history control when its owning request finishes in a hidden tab. Portal 70f387bb passed [Portal checks 46571266401](https://github.com/NextGenSoftwareUK/OPORTAL-JS/actions/runs/46571266401). Portal 1e11b99b passed the focused background response and ownership regression. Focused regressions also passed for send acknowledgement through token renewal (bbf168a6) and prevention of a chat start after an avatar change during recipient lookup (956b6a0c). Public dev /messages served script ce96956d8ab7, whose bytes matched the URL hash and contained all four fixes. Hosted realtime behavior and device acceptance remain open.
- [x] [Isolated chat renewal run 46575196969](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46575196969) held the native end-chat acknowledgement through token renewal. UI closure, participant-side removal and all five cleanup checks passed. Portal 78587f93, verifier 826eab7d, artifact 15452308816. WebSockets were blocked in this acceptance scope.
- [x] Our World is reachable from both menus. Portal 8458b27e passed checks and dev served the default fragment with a matching hash. [Run 46574614578](https://github.com/NextGenSoftwareUK/OPORTAL-JS/actions/runs/46574614578) verified signed-out navigation from both menus on desktop and phone. [Isolated Games renewal run 46575836574](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46575836574) used one real empty WEB5 result through WEB4 renewal and preserved the filter. Artifact 15452791784 confirmed all five cleanup checks. Populated renewal, signed-in hosted use and Unity remain open.
- [ ] Verify native WebSocket delivery in the real Messaging popup with HTTP message reads held. [Single-journey isolated run](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46580591436) uses verifier f3ef0189, portal 1379e1d9 and WEB4 85d41ba7. Hosted and multi-instance push remain open.
- [ ] Close remaining hosted and device journeys, including realtime messaging, browser backgrounding and applicable Unity/Our World flows. Keep shared place visits acceptance separate from device and hosted evidence.
- [x] [Isolated run 46558512490](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46558512490) verified one WEB6 SDK download on first AI open and rendered the model selector from the real authenticated WEB6 catalogue. Portal aa3ef06c and verifier f898b14b. Artifact 15443949674 confirms all five cleanup checks. Hosted AI and inference remain open.
- [x] [Isolated run 46560517955](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46560517955) verified that portal aa3ef06c preserved AI drafts across real WEB4 renewal and cleared them on logout before the fresh document signed in as a second owned avatar. Artifact 15445393230 confirmed all five cleanup checks. Hosted account switching remains open.

## 3. Startup and responsiveness

- [x] [Portal checks 46568060352](https://github.com/NextGenSoftwareUK/OPORTAL-JS/actions/runs/46568060352) passed at portal e2a14348 after fixture repairs across subscriptions, startup, Data, HyperDrive, Missions and Quests. The run verifies locked SDK delivery and cache keys. Vercel reported [preview deployment success](https://vercel.com/oasis-team/oportal/8JopcQa7PBveXVBXje34zUTuPHbB) for the same commit. Hosted browser journeys and latency remain open.

- [x] [Sign-in while the side menu is held](OPORTAL_SIGNIN_MENU_ORDER_2026-12-01.md) passed through real isolated WEB4.
- [x] [Run 46556967910](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46556967910), portal e4687816 and verifier fa18047a, requested Eggs first among 39 feature fragments, loaded the real WEB4 leaderboard and omitted the WEB6 SDK on ordinary startup. It observed 53 same-origin startup scripts. Artifact 15443909233 confirmed all five cleanup checks.
- [x] A bounded dev-alias sample returned HTTP 200 for /eggs and five sign-in/Eggs fragments. First-byte times were 442–479 ms. The five fragments and config matched e2a14348 source bytes. A [prior hosted Chromium run](https://github.com/NextGenSoftwareUK/OPORTAL-JS/actions/runs/46561728920) passed 205 signed-out checks, including desktop and phone login deep links. It skipped 80 checks and did not resolve the deployed source revision. Signed-in credentials were absent from that run.
- [ ] Measure hosted startup and popup latency with bounded observations and correlate slow stages with the deployed version. Isolated ordering and script counts leave hosted latency open.

## 4. Provider and HyperDrive release

- [ ] Close remaining native provider and capability acceptance in the agreed order, then verify automatic failover, replication and load balancing across the eligible real providers. [Release gates](HYPERDRIVE_V2_CURRENT_RELEASE_GATES.md).
