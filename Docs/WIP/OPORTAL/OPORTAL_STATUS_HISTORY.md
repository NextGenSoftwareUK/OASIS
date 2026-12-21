# OPORTAL status history (from HyperDrive CURRENT_STATUS)

- 20 December 2026, Pixel (Claude), phone layout after Tech Lead review: stat cards now sit two per row (an odd last card takes the row) with equal heights and padding, and tab rows wrap into even columns above one underline. An old `minmax(96px) !important` phone rule had squeezed three cards into one row. New layout rules fail on text within 8 px of its card edge, sibling stat cards of unequal height and stat labels over two lines; they failed the old live Games phone view as reported. Wallet portfolio and network counts now say Unavailable when the session fails. 123/123 runs pass locally and on the live domain. [dev 1ccae20](https://github.com/NextGenSoftwareUK/OPORTAL-JS/commit/1ccae20) · [main f528cef](https://github.com/NextGenSoftwareUK/OPORTAL-JS/commit/f528cef)
- 20 December 2026, Pixel (Claude), popup layout **41/42** popups pass the layout rules at desktop 1440x900, iPad and Pixel 7 on Chromium (123/123 runs locally and on the live domain; admin needs a signed-in run). One shared layout system (`assets/css/popup-system.css`, spacing tokens 4 to 48 px) replaced the per-popup overrides; Karma is the reference look (Refresh above the stat cards, one stat-card style everywhere). The Playwright rules fail on controls under 8 px apart, cards under 12 px apart, padding under 12 px, sideways scroll, cut-off, overlapping or split words, phone touch targets under 44 px, and busy text still showing 8 s after opening. No screen shows a dash: loads end in data, "Unavailable" or an error with Retry. All `scripts/test-*.mjs` contract tests pass (six stale fakes fixed). `main` now matches `dev` in code and the live site serves the new CSS. Games shows 0 because nothing is published on dev since the database wipe (STARNET seed session). Signed-in gallery, Firefox and WebKit are still open; every OPORTAL Actions job is refused by GitHub billing (ACTIONS-FOR-DAVID). [Gallery](https://github.com/NextGenSoftwareUK/OPORTAL-JS/blob/dev/tests/e2e/gallery/popups/index.html) · [dev d5efc65](https://github.com/NextGenSoftwareUK/OPORTAL-JS/commit/d5efc65) · [main 1ff6880](https://github.com/NextGenSoftwareUK/OPORTAL-JS/commit/1ff6880)
- 20 December 2026, Mike (GPT), Subscription Admin **65/65**. Hosted dev published one immutable version against the deployed WEB6 namespace repair; all 123 model entries and pricing fields matched the prior catalogue and the active version and audit were visible after reopening. The first test compared server-generated audit fields as client content; corrected the assertion and verified read-only without republishing. [Native Mongo CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49359863112). Functional breadth is now **2365/2373**.
- 20 December 2026, Mike (GPT), Founders activation **7/9**. Dev service sign-in verified; test owner notifications routed to Resend's simulated-delivery address, a new disposable Stripe PaymentIntent was accepted, and one Devnet mint returned `mint_unknown` because the new buyer avatar had no linked Solana wallet. Finalized wallet signatures and token accounts were empty; preserve the paid order and integrate the existing wallet-link repair before an authorized retry. [Dev deployment](https://vercel.com/oasis-team/nft-founders-landing-page-dev/dpl_FQXxao7QvwVg2BDpX1hbx3NXonwu) · [Wallet-link branch](https://github.com/NextGenSoftwareUK/NFTFoundersLandingPage/tree/fix/founders-link-buyer-wallet).

- 20 December 2026, Mike (GPT), HyperDrive **30/30**. Hosted desktop Edge saved Memory cache, 16 MiB and 120 seconds, independently read the persisted and effective policies, then restored the fixture's inherited policy. [WEB4 build passed](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49782094692) · [Hosted CI runner refused before startup](https://github.com/NextGenSoftwareUK/OPORTAL-JS/actions/runs/50596508641).
- 20 December 2026, Mike (GPT), Settings **36/36**. Real sign-in and Contact Support's exact generated email URI passed in hosted desktop Edge, per Tech Lead acceptance. [Focused browser CI](https://github.com/NextGenSoftwareUK/OPORTAL-JS/actions/runs/50597361556).
- 20 December 2026, Mike (GPT), Subscription **62/66**. Enterprise Contact Sales' exact generated recipient and subject passed in hosted desktop Edge. Created and independently verified a dedicated dev test subscriber and pooled Bronze app, bound the Sandbox Stripe key and fixture credentials to protected CI secrets, and queued checkout provisioning. [Contact CI](https://github.com/NextGenSoftwareUK/OPORTAL-JS/actions/runs/50597361556) · [Sandbox checkout CI](https://github.com/NextGenSoftwareUK/OPORTAL-JS/actions/runs/50597035612).
- 20 December 2026, Mike (GPT), Founders activation **7/9**. Authenticated a dedicated dev service Wizard and bound its credentials solely to the dedicated dev Vercel project; [redeployment](https://vercel.com/oasis-team/nft-founders-landing-page-dev/dpl_6hcR4dri7m6fRtx1K4nFtuDW4V7p) is READY. Durable activation manager and client remain under qualification. [Native CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/50595607578) · [WEB4 build](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/50596003343).
- 20 December 2026, Mike (GPT), removed owned local Playwright dependencies, authentication state, test outputs and temporary credential inputs after browser verification. Functional breadth **2363/2373**, release checklist **19/24**, gallery-approved **0/59**.

- 16 December 2026, Mike (GPT), HyperDrive 27/30. Native cache CI and 10/10 local checks passed. The combined build stopped at checkout because the override used a short SHA. Dispatched the full revision. [Replacement WEB4 build](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49782094692)

## 15 December 2026 — Authentication and Karma browser matrix

Mike (GPT) verified real dev WEB4 sign-in and the missing-account recovery request in all nine browser and size combinations. All three authentication popups passed local layout and axe checks in 27/27 combinations. Karma and Karma Ledger passed 18/18 local functional cases against dev WEB4. Registration, verification email and recovery delivery still require sandbox inbox evidence. Approved gallery remains **0/59** pending CI and screenshot approval. [Evidence](Evidence/OPORTAL_LOCAL_AUTHENTICATED_BROWSER_MATRIX_2026-12-15.md)

## 15 December 2026 — Dashboard, menus, Avatar Search and Notifications

Mike (GPT) verified these changes using local Playwright against real dev APIs where the actions call a backend. Approval remains **0/59** pending CI and screenshot review. [Browser matrix evidence](Evidence/OPORTAL_LOCAL_AUTHENTICATED_BROWSER_MATRIX_2026-12-15.md) · [Review gallery](https://github.com/NextGenSoftwareUK/OPORTAL-JS/blob/dev/tests/e2e/gallery/index.html)

## 15 December 2026 — Standalone account and Developer Portal matrix checks

Mike (GPT) ran local checkout tests using Chromium, Firefox and WebKit at desktop, iPad and Pixel 7 sizes. WEB4 rejected the synthetic email verification token and showed the correct waiting state in 9/9 combinations. The Developer Portal’s four Sandboxes destinations opened their published pages in 36/36 link checks, and both training PDFs opened in 18/18 checks. The Developer Portal layout passed in all nine combinations after the framework table reflow. Firefox axe still reports missing landmarks and headings inside the third-party YouTube documents. The current approved gallery count remains **0/59**. [Developer Portal layout](https://github.com/NextGenSoftwareUK/OPORTAL-JS/commit/883c7bb) · [Provider Health changes](https://github.com/NextGenSoftwareUK/OPORTAL-JS/commit/387685f8d1d4fa39a32b17fa1835a839fdb82089) · [Gallery](https://github.com/NextGenSoftwareUK/OPORTAL-JS/blob/dev/tests/e2e/gallery/index.html)

Provider Health issued all seven dev probes in each of the nine combinations. WEB4 returned a healthy result for manual and automatic refresh. The test verified the pending indicator, disabled manual button, polling toggle and dismissal. The popup passed layout and axe in all nine combinations and still needs screenshot approval. GitHub refused the current jobs before they started. [Runner annotation](https://github.com/NextGenSoftwareUK/OPORTAL-JS/actions/runs/49486014984/job/152340799799)

## 15 December 2026 — GitHub Actions runner access

The latest OPORTAL Playwright run ended before a runner started any test. GitHub flagged account payment or Actions spending limits. Local coverage can continue while the owner action is open. The approved gallery remains at **0/59**. Founders dev now returns the correct local checkout origin on preflight for the activation endpoint. [OPORTAL CI](https://github.com/NextGenSoftwareUK/OPORTAL-JS/actions/runs/49476254406) · [Founders change](https://github.com/NextGenSoftwareUK/NFTFoundersLandingPage/pull/6)

## 15 December 2026 — Password screens and Founders dev activation

Mike (GPT) repaired reset and activation layout and accessibility, and verified the password controls locally in Chromium at all three sizes (6/6). The hosted dev activation error flow passed all three Chromium sizes against the real Founders API, including visible progress, a disabled submit button, and the invalid-key response. Successful activation and expired-link resend remain open. A separate Founders checkout fix addresses a real dev CORS mismatch. Screenshot review and complete action verification remain open for **0/59 screens approved**. [Gallery](https://github.com/NextGenSoftwareUK/OPORTAL-JS/blob/dev/tests/e2e/gallery/index.html) · [Portal CI](https://github.com/NextGenSoftwareUK/OPORTAL-JS/actions/runs/49476254406) · [Founders fix](https://github.com/NextGenSoftwareUK/NFTFoundersLandingPage/pull/6)

## 15 December 2026 — Repository visual review and screen checklist

Mike (GPT) added the OPORTAL screen groups to the master roadmap. The approved gallery and PNG baselines live in OPORTAL-JS. CI compares baselines without updating them and retains failed-run debug artifacts for 30 days. The reset-password screen passed Chromium layout and axe checks at three sizes. Missing approved baselines correctly failed the snapshot gate. **0/59 screens approved**. [Repository gallery](https://github.com/NextGenSoftwareUK/OPORTAL-JS/blob/dev/tests/e2e/gallery/index.html) · [Browser CI](https://github.com/NextGenSoftwareUK/OPORTAL-JS/actions/runs/49475025943)

## 15 December 2026 — Three-engine Playwright matrix

Mike (GPT) pushed OPORTAL dev `b340b7a1dfa814df7d21f6bf93db3c33b29c1bba`. CI splits Chromium, Firefox, and WebKit, each at desktop 1440×900, iPad, and Pixel 7 sizes. Checkout tests use the dev WEB4 origin. CI retains review screenshots, including popup captures before close. The real dev sign-in passed the disabled button and Beaming in stage check locally. Firefox launch on the Windows workstation remains unverified. This is matrix infrastructure and existing coverage, with per-action and screenshot coverage still incomplete. [CI](https://github.com/NextGenSoftwareUK/OPORTAL-JS/actions/runs/49472652938)

## 14 December 2026 — Hosted release readiness

Mike (GPT) verified current WEB6 tariff validation without activating a version. The HyperDrive browser confirmed the three cache controls remain disabled while dev WEB4 reports the feature unavailable. Both subscriber and Settings mail actions reached their expected addresses in a hosted browser preflight. The Windows Outlook draft readbacks remain open. Breadth **2358/2373**, release checklist **19/24**. [WEB6 evidence](Evidence/OPORTAL_HOSTED_WEB6_PRICING_PUBLICATION_GATE_2026-12-06.md) · [HyperDrive evidence](Evidence/OPORTAL_HOSTED_HYPERDRIVE_CACHE_GATE_2026-12-14.md) · [Contact evidence](Evidence/OPORTAL_HOSTED_CONTACT_MAILTO_PREFLIGHT_2026-12-14.md)

## 14 December 2026 — Founders test orders and Sandboxes

Mike (GPT) verified both Founder payments in Stripe test mode. Issuance stopped at WEB4 service authentication before either activation link was sent. Four new Sandbox links passed on hosted dev. Breadth **2358/2373**, release checklist **19/24**. [Founders evidence](Evidence/OPORTAL_HOSTED_FOUNDER_TEST_ORDERS_2026-12-14.md) · [Sandboxes evidence](Evidence/OPORTAL_HOSTED_SANDBOX_LINKS_2026-12-14.md)

## 14 December 2026 — Developer Portal Sandboxes

Mike (GPT) added links to the standalone WEB4 and WEB6 sandboxes, HoloNET sandbox, and STARNET Store on OPORTAL dev `9da2b237f5`. Edge opened the intended public page in a new tab for all four links under both dev and live portal configuration, 8/8. The branded WEB4 and WEB6 dev aliases did not resolve and the Vercel branch previews required sign-in. Their public site pages already expose the dev APIs. Removed the copied WEB6 sandbox, its Docker asset copy, local launcher, and sandbox-specific WEB6 static middleware on the scoped OASIS branch. Hosted dev passed all four new-tab browser checks, 4/4. The WEB6 image removal is pending the [OASIS dependency CI check](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49425071991).


## 13 December 2026 — Hosted WEB6 Atlas publish diagnosis

Mike (GPT) ran one David-approved catalogue publish through dev OPORTAL. Validation passed. Atlas returned Mongo command code 8000 during write observation, before commit. A refresh confirmed the original version stayed active. The scoped command-name diagnostic is qualifying against an owned real Mongo replica set. Inventory remains **2354/2369** and the release checklist **19/24**. [Hosted evidence](Evidence/OPORTAL_HOSTED_WEB6_PRICING_PUBLICATION_GATE_2026-12-06.md) · [Native Mongo CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49214090794)

## 2026-12-13 — Five hosted companion links verified

All four deployed companion clients signed in to dev WEB4 and displayed the same numeric Karma balance. The five exact links opened their intended apps from shipping OPORTAL dev. Breadth is **2354/2369** and the roadmap is **19/24**. [Hosted companion evidence](Evidence/OPORTAL_COMPANION_DEPLOYMENT_SCOPE_2026-12-06.md)

## 2026-12-13 — Fixed portal preview build inputs and identified Founder Redis authentication failure

OPORTAL dev `4c282dd` keeps the endpoint-drift script and its allowlist in Vercel’s build input. A clean checkout filtered by the updated ignore rules passed installation and the full build. Vercel blocked automatic deployment because it could not match the commit author email to a GitHub account. A manual Preview redeploy is awaiting Vercel identity verification. [Deployment](https://vercel.com/oasis-team/oportal/HDEyBhDKadHAXXwE245dvnQkEsxp)

13 December 2026, Mike (GPT). The active Founders dev Vercel deployment `48CEaspz62JVXEbg8kXDbTdZ39X7` uses Founders source `2f3f0d9`. Its runtime logs report Redis `WRONGPASS invalid username-password pair`, including calls to `/api/sendEmail`. The dev project lists no marketplace storage integration. Update the deployment secret with the current credential for the approved isolated Redis instance, then verify the config route returns HTTP 200 before issuing fixtures. [Runtime logs](https://vercel.com/oasis-team/nft-founders-landing-page-dev/logs?deploymentIds=dpl_48CEaspz62JVXEbg8kXDbTdZ39X7) Breadth is **2349/2369** and the roadmap is **19/24**.

## 2026-12-13 — Developer Contact opened the correct Outlook draft

13 December 2026, Mike (GPT). In regular Windows Edge, the shipping development Developer Portal at `/developer` opened Microsoft Outlook when I clicked the exact footer Contact control. Outlook opened a new unsent compose window. Its recipient chip showed NextGen World Enquiries, and its contact card showed `enquiries@nextgenworld.co.uk`. The subject and body were empty. I closed the compose window without sending. This completes one device handoff. Breadth is **2349/2369** and the roadmap is **19/24**. [Device evidence](Evidence/OPORTAL_DEVELOPER_CONTACT_DESKTOP_HANDOFF_2026-12-06.md)

## 2026-12-13 — Founder dev still cannot connect to Redis

Founder dev source `2f3f0d9` already routes its public configuration, activation and resend through the reconnecting Redis client. Its public dev configuration still returns HTTP 503 with a Redis connection error. Restore and verify the isolated dev deployment’s `REDIS_URL` and service connectivity before issuing fresh and expired activation fixtures. OPORTAL dev still serves the activation page without the keyboard fix. Vercel returned HTTP 403 for the OASIS team, and GitHub reported zero self-hosted runners available to the portal repository. Breadth is **2348/2369** and the roadmap is **19/24**.

## 2026-12-13 — GitHub rejected portal checks before runner assignment

GitHub rejected portal run 49083539059 before assigning a runner. The job has no executed steps or logs. Its startup annotation directs the organization owner to Billing & plans because account payments have failed or the spending limit needs to be increased. The annotation does not distinguish between the two. [Portal checks](https://github.com/NextGenSoftwareUK/OPORTAL-JS/actions/runs/49083539059) All 52 checks passed locally on Node 22. Breadth is **2348/2369** and the roadmap is **19/24**.

Development contains the reviewed native WEB6 catalogue verifier in `68c69321d3` and the reviewed native WEB5 Our World verifier in `64ac3abc5b`. Those scoped merges carry the applicable changes from the original branches, whose histories also contain other work.

## 2026-12-13 — Founder activation keyboard fix verified locally

OPORTAL dev `2831491` restricts Enter submission to the password fields and respects the disabled Activate button. Headless Edge verified the exact committed file on loopback, and all 52 normal portal checks passed locally on Node 22. The Vercel preview failed, and hosted dev still serves the previous page. The Founders API returns HTTP 503 from its Redis-backed configuration. Hosted activation and resend remain open. Breadth is **2348/2369** and the roadmap is **19/24**. [Evidence](Evidence/OPORTAL_HOSTED_FOUNDER_ACTIVATION_DRAFTS_2026-12-06.md)

## 2026-12-13 — Normal Mongo integration passed after fixture correction

The normal Development run passed the OPORTAL merge’s MongoDB integration job. The standalone job excludes the replica-set-only name-claim tests, which remain in the dedicated native workflow. Security Scan, Solution Integrity, Weaviate and Qdrant still failed in that run. The portal remains **2348/2369** and the roadmap remains **19/24**. [Normal CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49070803219)

## 2026-12-12 — Scoped Subscription Admin verifier passed

The shipping browser submitted the exact publish reason, activated the isolated WEB6 catalogue and matched the refreshed editor with an independent Mongo-backed API read. Hosted activation is open. Breadth is **2348/2369** and the roadmap is **19/24**. [Scoped integration CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/48965055870)

## 2026-12-12 — Both Our World menus passed after the Development merge

A signed-in browser opened the default and grouped Our World links. Both displayed the exact published game record read from isolated WEB5. The grouped menu waited for the signed-in dashboard and its nested submenu before the click. Breadth is **2348/2369** and the roadmap is **19/24**. [Merged-branch CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/48964262522)

## 2026-12-12 — Reran merged Subscription Admin and Our World

Subscription Admin submitted the exact publish reason, activated the new catalogue and read it back through real WEB6 on isolated Mongo. Hosted activation is open. The Our World shipping browser rerun failed and both menu checks returned to pending. Breadth is **2346/2369** and the roadmap is **19/24**. [Subscription Admin CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/48945166787) [Our World CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/48945166942)

## 2026-12-06 — Hosted app overage consent passed

The shipping app-owner Usage panel saved bound consent and the USD 0.50 cap. WEB4 readback verified the saved policy. The browser restored disabled overages, then admin cleanup disabled the app and removed the owner. No statements or charges. Breadth is **2348/2369**. [Hosted evidence](Evidence/OPORTAL_HOSTED_APP_OVERAGE_CONSENT_2026-12-06.md)

## 2026-12-06 — Hosted personal overage consent and companion readiness

The shipping Usage page saved bound personal consent and the USD 0.50 cap, then restored disabled future overages with no charges or statements. The four companion builds passed sign-in through real dev WEB4 and are on review branches. Companion live deployment is open. Breadth is **2347/2369** and roadmap is **19/24**. [Billing receipt](Evidence/OPORTAL_HOSTED_PERSONAL_OVERAGE_CONSENT_2026-12-06.md)

## 2026-12-06 — Both Our World menu catalogue checks passed

The grouped and default Our World menu links each showed the exact published game from real isolated WEB5. Breadth is **2346/2369**. [Browser evidence](Evidence/OPORTAL_ISOLATED_OUR_WORLD_BOTH_MENUS_2026-12-06.md)

## 2026-12-06 — Landing OASIS IDE link repaired

The shipping landing footer opened the public OIDE release in a new background Edge tab. Landing is **108/108** and portal breadth is **2344/2369**. [Hosted evidence](Evidence/OPORTAL_HOSTED_LANDING_OIDE_2026-12-06.md)

## 2026-12-06 — Private repository links hidden

Hosted dev serves 31 private links as commented markup. The three open private repository cards are out of the active inventory, now **2343/2369**. [Hosted verification](Evidence/OPORTAL_HOSTED_PRIVATE_REPOSITORY_LINKS_HIDDEN_2026-12-06.md)

## 2026-12-06 — OASIS Development CI repair passed

[PR 551](https://github.com/NextGenSoftwareUK/OASIS/pull/551) passed all 52 applicable jobs in the [CI pipeline](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47690907279). Solution Integrity, the native and shipping MinIO tests, Memcached integration, and the STAR integration restore, build, and test all passed. The [subscription protocol run](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47690907166) passed separately. OPORTAL breadth remains 2343/2372.

## 2026-12-06 — real MinIO and Memcached CI passed

The [final PR run](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47690907279) passed Solution Integrity, MinIO integration and conformance, and Memcached integration. The STAR integration restore passed with the aligned gRPC reference. Its build and tests were still running at 19:53 UTC. The hosted breadth count remains 2343/2372.

## 2026-12-06 — hosted WEB10 GraphQL query passed

The authorized WEB10 API returned HTTP 200. The shipping Developer Portal then ran the exact signed-in query and displayed the real Query response. Developer Portal is 1154/1163 and overall breadth is 2343/2372, with 1330 hosted checks. The roadmap checklist is 19/24. [Hosted receipt](Evidence/OPORTAL_HOSTED_DEVELOPER_GRAPHQL_2026-12-04.md)

## 2026-12-06 — Solution Integrity passed and the final CI fixtures were updated

The [parent CI run](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47689393330) passed Solution Integrity, including solution coverage, all eight upstream pins, and generated WEB6 catalogue checks. Development now pins the regenerated WEB6 source. [PR 551](https://github.com/NextGenSoftwareUK/OASIS/pull/551) carries the remaining solution, MinIO and Memcached fixture, and STAR integration-test restore corrections. Its manifest conflict with the landed WEB6 pin was resolved. Hosted breadth remains 2342/2372.

## 2026-12-06 — generated WEB6 MCP catalogue synchronized

The [revised parent CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47687967771) passed solution coverage and the eight submodule branch checks, then found one stale generated npm MCP description. The [one-line WEB6 correction](https://github.com/NextGenSoftwareUK/OASIS-WEB6/pull/50) passed its secret scan and landed on Development at `0d663d5f40`. Both generators are clean for 531 tools. [Parent PR 551](https://github.com/NextGenSoftwareUK/OASIS/pull/551) pins the exact revision. Breadth remains 2342/2372.

## 2026-12-06 — upstream pins aligned and MinIO fixture wired

The existing STAR ODK, OASIS Core and ONODE Core pins were fast-forwarded onto their upstream Development branches at the exact revisions already qualified in the parent. The current [PR 551](https://github.com/NextGenSoftwareUK/OASIS/pull/551) candidate passes all eight submodule branch checks locally. It also binds the MinIO native-import test to the existing real integration fixture. New CI is in progress. Hosted breadth stays at 2342/2372.

## 2026-12-06 — revised solution and WEB6 pin CI result

The [revised CI run](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47686182821) covered all 1035 projects and passed the WEB6 submodule branch check. STAR ODK, OASIS Core, and ONODE Core remain off branch, and the separate MinIO integration job failed. The [protocol run](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47686182793) was publishing the source graph at 18:46 UTC. A fresh hosted WEB10 read still returned HTTP 401 at 18:41 UTC. Breadth remains 2342/2372.

## 2026-12-06 — solution coverage passed and upstream pins remain open

[PR 551](https://github.com/NextGenSoftwareUK/OASIS/pull/551) passed the CI coverage step with 1035/1035 projects. The next gate flagged WEB6 as behind Development and STAR ODK, OASIS Core, and ONODE Core as off branch. The PR now aligns WEB6 to its Development merge commit with the exact same tested source tree. Railway manifest and dependency ancestry checks passed locally. The other three pins have different trees and need their owners to reconcile them. Hosted breadth remains 2342/2372. [CI run](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47683888957)

## 2026-12-06 — merged WEB10 and WEB6 protocol CI passed

The [Development run](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47679208800) passed its complete protocol ledger and published the exact WEB4–WEB10 source graph. The 27 pre-existing missing solution registrations are addressed in [draft PR 551](https://github.com/NextGenSoftwareUK/OASIS/pull/551), pending repository CI with submodules. The hosted WEB10 query and the WEB6 image action remain open. Breadth stays at 2342/2372.

## 2026-12-06 — WEB10 live authority comparison and WEB6 pricing gate

The CI-tested WEB10 and WEB6 changes landed in Development at `39c4be4c1e10`. The hosted browser WEB10 query still returned HTTP 401 while the Railway environment deployment was in progress. A fresh shared WEB4 session returned Query on WEB9 and the same rejection on WEB10. Dev WEB6 still uses the legacy catalogue with zero unit rates, so image generation remains open. Breadth stays at 2342/2372. [GraphQL evidence](Evidence/OPORTAL_HOSTED_DEVELOPER_GRAPHQL_2026-12-04.md) [Image evidence](Evidence/OPORTAL_HOSTED_WEB6_IMAGE_RECONCILIATION_2026-12-06.md)

## 2026-12-06 — WEB6 image preflight protocol CI passed

The [targeted protocol run](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47672500952) passed the native recovery and provider measurement tests and published the WEB4–WEB10 source graph. [WEB6 PR 49](https://github.com/NextGenSoftwareUK/OASIS-WEB6/pull/49) merged with the exact tested source commit reachable from WEB6 Development. [OASIS PR 549](https://github.com/NextGenSoftwareUK/OASIS/pull/549) pins that source and keeps the Railway manifest aligned. The hosted Stability image action still needs provider readiness and a successful image receipt. Breadth stays at 2342/2372.

## 2026-12-06 — WEB10 protocol CI passed

The [targeted protocol run](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47670941858) passed the compiled WEB4 controller tests, WEB6 recovery and provider measurement tests, and source publish through WEB10. [PR 548](https://github.com/NextGenSoftwareUK/OASIS/pull/548) is ready. The signed-in hosted WEB10 Developer Portal query remains unverified. Breadth stays at 2342/2372.

## 2026-12-06 — WEB10 repository-wide CI diagnosis

The broader [OASIS CI run](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47670941944) reported 27 provider or test-host projects outside its solution coverage. All 27 paths existed before the WEB10 startup patch. The patch changes only WEB10 Program.cs. The separate [protocol run](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47670941858) and hosted Developer Portal Run query action remain the verification steps for this item. Breadth stays at 2342/2372.

## 2026-12-06 — actual Settings reset email delivered

The shipping Settings action requested one dev reset email. The owned mailbox received it and its exact dev link loaded the reset form without a redirect. Settings is 35/36 and breadth is 2342/2372. [Hosted receipt](Evidence/OPORTAL_HOSTED_SETTINGS_RESET_DELIVERY_2026-12-06.md)

## 2026-12-06 — hosted Founder activation draft fields verified

Both password fields accept and retain independent typed drafts and can be cleared. Activate and Resend still need the isolated activation fixture. Founder activation is 7/9, and breadth is 2341/2372. [Hosted receipt](Evidence/OPORTAL_HOSTED_FOUNDER_ACTIVATION_DRAFTS_2026-12-06.md)

## 2026-12-06 — protected source sign-in handoffs verified

All three restricted Developer Portal links opened the GitHub sign-in form with the correct return repository. Full authenticated browser repository rendering remains open. Breadth is 2339/2372. [Developer evidence](Evidence/OPORTAL_DEVELOPER_REMAINING_RESOURCE_AUDIT_2026-12-06.md)

## 2026-12-06 — image and WEB10 fixes in CI

One hosted Stability image request failed before a provider attempt was recorded. WEB6 PR 49 and OASIS PR 549 record known preflight failures explicitly. OASIS PR 548 initializes WEB10 login authority on ordinary hosts. A third dev avatar had no eligible personal overage statements or owned apps. The latest twelve public HoloNET descriptions are substantive. Breadth remains 2339/2372. [Image evidence](Evidence/OPORTAL_HOSTED_WEB6_IMAGE_RECONCILIATION_2026-12-06.md) [WEB10 PR](https://github.com/NextGenSoftwareUK/OASIS/pull/548)

## 2026-12-06 — five hosted GraphQL browser flows verified

The Developer Portal now opens the authenticated query form on each of the six cards. WEB5–WEB9 returned the queried root. WEB10 rejects the current dev session. The signed-out Beam In handoff passed after requiring the explicit active portal session. Breadth is 2339/2372. [GraphQL evidence](Evidence/OPORTAL_HOSTED_DEVELOPER_GRAPHQL_2026-12-04.md)

## 2026-12-06 — hosted NFT collection explorer verified

A spare dev avatar had a populated Collection field on a real WEB4 NFT record. The exact link opened the OASIS Founders Collection mint on Solana Devnet. NFT Wallet is 84/85 and breadth is 2330/2368. [Hosted NFT evidence](Evidence/OPORTAL_HOSTED_NFT_DEVNET_EXPLORER_2026-12-06.md)

## 2026-12-06 — framework source labels verified on hosted dev

Angular, Vue and Svelte companion cards now say SOURCE and point to the original public repositories. The three live deployment checks stay open. Breadth remains 2329/2368. [Developer Portal evidence](Evidence/OPORTAL_DEVELOPER_REMAINING_RESOURCE_AUDIT_2026-12-06.md)

## 2026-12-06 — hosted WEB6 chat Send and Enter verified

Both controls returned replies from real WEB6 on the spare Bronze dev avatar. Subscription Usage recorded two included requests. AI is 38/39 and breadth is 2329/2368. [Hosted receipt](Evidence/OPORTAL_HOSTED_WEB6_CHAT_ALLOWANCE_2026-12-06.md)

## 2026-12-06 — four hosted Stripe Sandbox checkout actions verified

A spare dev avatar activated Free, resumed and cancelled an unfinished checkout, then completed a separate Stripe Sandbox checkout and read back Bronze active. Subscription is 59/66 and breadth is 2327/2368. [Hosted receipt](Evidence/OPORTAL_HOSTED_STRIPE_SANDBOX_CHECKOUT_2026-12-06.md)

## 2026-12-06 — standalone ONODE Service download verified

The hosted Developer Portal opened the exact public release with separate Windows, Intel macOS and Linux Service archives. The published digests matched and the Windows archive contained the standalone executable. Breadth is 2323/2368. [Hosted evidence](Evidence/OPORTAL_HOSTED_ONODE_SERVICE_DOWNLOAD_2026-12-06.md)

## 2026-12-06 — OGEditor SDK public release verified

The hosted landing link and both Developer Portal controls opened the actual standalone SDK release. All three package downloads passed SHA-256 and ZIP integrity checks. Breadth is 2322/2368. [Hosted OGEditor evidence](Evidence/OPORTAL_HOSTED_OGEDITOR_SDK_DOWNLOADS_2026-12-06.md)

## 2026-12-06 — OIDE and HyperDrive installers restored

Both OIDE controls and the HyperDrive Client control opened the exact public releases from the shipping portal. Developer Portal is 1141/1159 and breadth is 2319/2368. [Hosted evidence](Evidence/OPORTAL_HOSTED_OIDE_HYPERDRIVE_DOWNLOADS_2026-12-06.md)

## 2026-12-06 — original HoloNET Manager MSI restored

The hosted Developer Portal started the exact published v3.1.0 MSI download. Independent public readback matched the original checksum. Developer Portal is 1138/1159 and breadth is 2316/2368. [Hosted download](Evidence/OPORTAL_HOSTED_HOLONET_MANAGER_DOWNLOAD_2026-12-06.md)

## 2026-12-06 — fourteen legacy SDK downloads verified

All fourteen shipping Developer Portal buttons started a download and each ZIP matched the corresponding archive from the pinned STAR source. Developer Portal is 1137/1159 and breadth is 2315/2368. [Hosted downloads](Evidence/OPORTAL_HOSTED_LEGACY_SDK_DOWNLOADS_2026-12-06.md)

## 2026-12-06 — CI passed on the current portal dev commit

Portal dev `e1c70be` passed [Portal checks](https://github.com/NextGenSoftwareUK/OPORTAL-JS/actions/runs/47642128522), [Mobile apps](https://github.com/NextGenSoftwareUK/OPORTAL-JS/actions/runs/47642128474) and [OPORTAL e2e](https://github.com/NextGenSoftwareUK/OPORTAL-JS/actions/runs/47642128454). Workflow summaries confirm suite completion. Breadth stays at 2301/2368 pending action-level evidence for the remaining controls. David confirmed hosted dev uses an Atlas database separate from live. [Hosted billing evidence](Evidence/OPORTAL_HOSTED_DEV_PLANS_AND_BILLING_2026-12-06.md)

## 2026-12-06 — AI consent notice opens hosted billing settings

The real dev WEB6 Chat request returned the overage-consent notice. Open billing settings opened the signed-in Subscription Usage tab and loaded the existing allowance and consent status. No consent was accepted. AI is 36/39 and inventory is 2301/2368. [Hosted AI evidence](Evidence/OPORTAL_HOSTED_WEB6_OPENSERV_AVAILABILITY_2026-12-06.md)

## 2026-12-06 — landing release proof reconciled

The OASIS IDE Marketplace link still returns 404 and was already open. The earlier landing ecosystem receipt had credited the reachable ODOOM Editor page as the OGEditor SDK. The archive inspection proved the SDK contents absent, so that landing credit was removed. Landing is 106/108 and inventory is 2300/2368. [Download evidence](Evidence/OPORTAL_DOWNLOAD_ROUTES_2026-12-04.md)

## 2026-12-06 — official public WEB4 and WEB5 SDK package links verified

Portal dev 5b16f14 repaired both JavaScript SDK controls. Each hosted dev click opened its exact public npm package and showed installation instructions. The registry confirmed both versioned download tarballs. Developer Portal is 1123/1159 and inventory is 2301/2368. [Device evidence](Evidence/OPORTAL_DEVICE_PUBLIC_JAVASCRIPT_SDK_LINKS_2026-12-06.md)

## 2026-12-06 — NFT Owner Wallet verified from finalized holdings

The shipping NFT detail read native WEB4 wallet balances, identified the wallet holding the exact mint, and opened its Devnet transaction history. Official Solana RPC confirmed one finalized token account holding the mint. NFT is 83/85 and inventory is 2299/2368. [Hosted NFT evidence](Evidence/OPORTAL_HOSTED_NFT_DEVNET_EXPLORER_2026-12-06.md)

## 2026-12-06 — hosted NFT links open the correct Solana network

Portal dev 0de2be5 corrected the Devnet links for dev WEB4. Mint Tx and Send Tx rendered the exact finalized records, and Token Address rendered the expected mint. NFT is 82/85 and inventory is 2298/2368. [Hosted browser evidence](Evidence/OPORTAL_HOSTED_NFT_DEVNET_EXPLORER_2026-12-06.md)

## 2026-12-06 — sandbox cancellation and renewal restored

Stripe Sandbox scheduled cancellation at period end. WEB4 My Subscription changed from Renews to Ends. Stripe renewal then undid the change and WEB4 reread Bronze active and Renews. Stripe and the browser displayed different calendar days for the same cycle boundary. Subscription is 55/66 and inventory is 2295/2368. [Hosted billing evidence](Evidence/OPORTAL_HOSTED_DEV_PLANS_AND_BILLING_2026-12-06.md)

## 2026-12-06 — Gold sandbox plan change verified

Gold Subscribe led to the Stripe Sandbox confirmation. After confirming, Stripe showed Gold current and WEB4 My Subscription rendered Gold active. The original Bronze tier was restored and reread through WEB4. Subscription is 54/66 and inventory is 2294/2368. [Hosted billing evidence](Evidence/OPORTAL_HOSTED_DEV_PLANS_AND_BILLING_2026-12-06.md)

## 2026-12-06 — Silver and Bronze verified through Stripe Sandbox and WEB4

The authorized dev account changed from Bronze to Silver in Stripe Sandbox and My Subscription read Silver active after return. A second pass through the Bronze card restored the original tier, and My Subscription independently read Bronze active. Subscription is 53/66 and inventory is 2293/2368. [Hosted billing evidence](Evidence/OPORTAL_HOSTED_DEV_PLANS_AND_BILLING_2026-12-06.md)

## 2026-12-06 — Stripe sandbox Orders PDF verified

The existing Orders action handed off the Stripe PDF URL. Opening the same runtime URL in the observed tab emitted a download event with a PDF file. Subscription is 51/66 and inventory is 2291/2368. [Hosted billing evidence](Evidence/OPORTAL_HOSTED_DEV_PLANS_AND_BILLING_2026-12-06.md)

## 2026-12-06 — four ecosystem links fixed and verified on dev

OPORTAL dev 5aa1367 aligns Global Healing Network, Sovereign Trust and both Justice League Academy controls with the canonical public OASIS destinations. The shipping Developer Portal clicks opened all four expected pages and rendered their identities. Developer Portal is 1121/1159 and the inventory is 2290/2368. [Ecosystem browser receipts](Evidence/OPORTAL_DEVICE_CANONICAL_ECOSYSTEM_LINKS_2026-12-06.md)

## 2026-12-06 — five public X controls verified and one link corrected

The interactive browser rendered all three Developer Portal profiles and two landing profiles. The obsolete landing HoloNET handle returned 404. Portal dev 85f99d1 aligned it with the verified HoloNET account. The corrected landing control rendered @H0L0NET after deployment, completing 6/6 X controls. Inventory is 2286/2368. [Profile evidence](Evidence/OPORTAL_DEVICE_PUBLIC_X_PROFILES_2026-12-06.md)

## 2026-12-06 — OpenSea public collection verified in background browser

The exact Developer Portal OpenSea NFT Store link opened a new tab showing The OASIS & Our World and 25 items. The device pass agrees with the muted Windows Edge receipt. Both earlier hosted CI runs still carry their original timeout results. Developer Portal is 1114/1159 and inventory is 2280/2368. [OpenSea evidence](Evidence/OPORTAL_HOSTED_WINDOWS_OPENSEA_FOLLOWUP_2026-12-06.md)

## 2026-12-06 — NFT Last Sale explorer renders the exact transaction

The isolated native browser opened the canonical URL. The background browser on Windows loaded the same signature on Solana Mainnet and displayed Success and Finalized. This completes the exact action with paired browser evidence. NFT is 79/85 and the inventory is 2279/2368. [NFT Last Sale evidence](Evidence/OPORTAL_NATIVE_NFT_LAST_SALE_COPY_2026-12-06.md)

## 2026-12-06 — reconcile the enabled warning email action

Isolated CI used the exact portal button and real Resend submission, then read one durable owner-scoped acknowledgement after two clicks. Subscription is 50/66 and inventory is 2278/2368. Hosted and inbox delivery are still open. [Isolated warning email evidence](Evidence/OPORTAL_ISOLATED_USAGE_WARNING_EMAIL_2026-12-06.md)

## 2026-12-06 — hosted development Plans and Stripe billing handoff

Signed-in Plans rendered all five tiers and exact GBP monthly prices. Manage billing opened the labelled Stripe sandbox and returned to the dev My Subscription screen. Orders also opened the existing Stripe sandbox invoice, which displayed as paid. The Invoice PDF click did not produce an observable download. Subscription is 49/66, the inventory is 2277/2368 and the release checklist is 19/24. [Hosted browser evidence](Evidence/OPORTAL_HOSTED_DEV_PLANS_AND_BILLING_2026-12-06.md)

## 2026-12-06 — public development plan catalogue available

Development WEB4 returned all five public plans and positive monthly prices for all three paid plans. Authenticated portal and checkout verification still require confirmed isolated account and accounting stores. The inventory remains 2274/2368. [Public catalogue evidence](Evidence/OPORTAL_HOSTED_PUBLIC_STRIPE_CATALOGUE_2026-12-06.md)

## 2026-12-06 — subscriber Plans coverage reconciliation

The carried Plans read receipt covered the active Free subscription, which already has its own credit. The published-price catalogue remains open. Subscription is 46/66 and the inventory is 2274/2368. [Exact remaining subscriber controls](Evidence/OPORTAL_SUBSCRIBER_REMAINING_CONTROLS_2026-12-06.md)

## 2026-12-06 — Developer Portal reference sweep and exact remaining controls

Both hosted CI batches passed all fourteen exact documentation controls. Reconciliation gives 814/814 for the framework matrix and 299/345 for other Developer controls. Developer Portal is 1113/1159 and overall inventory is 2275/2368. The audit lists the 46 remaining Developer controls and their current gates. [Accepted reference receipts](Evidence/OPORTAL_HOSTED_DEVELOPER_QUICK_DOCUMENTATION_2026-12-06.md) [Exact remaining controls](Evidence/OPORTAL_DEVELOPER_REMAINING_RESOURCE_AUDIT_2026-12-06.md)

## 2026-12-06 — hosted Windows OpenSea handoff remains open

Windows GitHub Actions reached the exact public collection URL and timed out waiting for the collection identity. The passing workstation Windows browser result remains separate. Inventory stays 2268/2368. [Windows hosted evidence](Evidence/OPORTAL_HOSTED_WINDOWS_OPENSEA_FOLLOWUP_2026-12-06.md)

## 2026-12-06 — Developer Portal Ecosystem illustration inventory

The Ecosystem illustration has no link or click handler. The ten interactive infographic links retain their own hosted receipts. Developer Portal is 1106/1159 and inventory is 2268/2368. [Interactive infographic evidence](Evidence/OPORTAL_HOSTED_RESOURCES_2026-12-04.md)

## 2026-12-06 — hosted Developer Portal reference documents

Hosted Chromium opened the exact Investor Evaluation Guide, HyperDrive Whitepaper, Cosmic ORM Whitepaper and Docker Deployment controls. Developer Portal is 1106/1160 and inventory is 2268/2369. [Hosted reference evidence](Evidence/OPORTAL_HOSTED_DEVELOPER_REFERENCE_DOCS_2026-12-06.md)

## 2026-12-06 — native app consent draft

The owner changed and restored the exact app Usage consent checkbox. Independent native WEB4 readback confirmed the original terms and settings were still saved. Subscription is 47/66 and inventory is 2264/2369. [App consent evidence](Evidence/OPORTAL_NATIVE_APP_CONSENT_DRAFT_2026-12-06.md)

## 2026-12-06 — native app Billing no-charge result and personal Retry

App Usage showed no charges for an empty month and its statement list stayed empty. Personal Usage retried the exact original billing request and independently confirmed no statement was created. Subscription is 46/66 and inventory is 2263/2369. [App no-charge evidence](Evidence/OPORTAL_NATIVE_APP_EMPTY_MONTH_BILLING_2026-12-06.md) [Personal retry evidence](Evidence/OPORTAL_NATIVE_PERSONAL_BILLING_RETRY_2026-12-06.md)

## 2026-12-06 — native billing drafts and retry, hosted NuGet and sites

Personal Usage verified the cap and consent drafts against real WEB4. App billing retried the exact original request and independently confirmed an empty statement list. Hosted Chromium verified four exact Developer Portal controls. Subscription is 44/66, Developer Portal is 1102/1160 and inventory is 2261/2369. [Personal drafts](Evidence/OPORTAL_NATIVE_PERSONAL_OVERAGE_DRAFTS_2026-12-06.md) [App retry](Evidence/OPORTAL_NATIVE_APP_BILLING_RETRY_CONTROL_2026-12-06.md) [Hosted destinations](Evidence/OPORTAL_HOSTED_DEVELOPER_NUGET_AND_SITE_CONTROLS_2026-12-06.md)

## 2026-12-06 — hosted Developer Portal repository and resource lists

Hosted Chromium verified ten exact public repository controls and four separate documentation or release links. Developer Portal is 1098/1160 and inventory is 2254/2369. [Hosted resource list evidence](Evidence/OPORTAL_HOSTED_DEVELOPER_RESOURCE_LIST_2026-12-06.md)

## 2026-12-06 — exact published Plans card inventory

The four separate Plans Subscribe buttons are listed under their native plan identities. The earlier native Free activation credit belongs to the distinct My Subscription fallback. Subscription is 41/66 and inventory is 2240/2369. [Plans card evidence](Evidence/OPORTAL_SUBSCRIPTION_PLAN_CARD_CONTROLS_2026-12-06.md)

## 2026-12-06 — Enterprise Contact Sales inventory

Added the distinct Enterprise action generated from the real plan catalogue. Its unsent mail draft still needs end-to-end verification. Subscription is 41/64 and inventory is 2240/2367. [Enterprise control evidence](Evidence/OPORTAL_ENTERPRISE_CONTACT_SALES_CONTROL_2026-12-06.md)

## 2026-12-06 — unfinished checkout continuation inventory

Added both exact actions generated when WEB4 reports an open original checkout. Resume and Cancel need the existing isolated Stripe test fixture. Subscription is 41/63 and inventory is 2240/2366. [Checkout control evidence](Evidence/OPORTAL_UNFINISHED_CHECKOUT_CONTROLS_2026-12-06.md)

## 2026-12-06 — personal Usage overage controls and native no-charge result

Added five separately rendered personal billing controls and mapped the exact Pay incurred overages now button to the accepted native no-charge result and empty statement readback. Subscription is 41/61 and inventory is 2240/2364. Stripe payments stay open. [Personal overage evidence](Evidence/OPORTAL_NATIVE_PERSONAL_OVERAGE_CONTROLS_2026-12-06.md)

## 2026-12-06 — exact native Retry orders control

The accepted isolated browser retried Orders by keyboard, rendered the saved native invoice and restored focus. The inventory also uses the exact View invoice and Invoice PDF labels. Subscription is 40/56 and inventory is 2239/2359. [Orders retry evidence](Evidence/OPORTAL_NATIVE_SUBSCRIBER_ORDERS_RETRY_2026-12-06.md)

## 2026-12-06 — exact native checkout recovery control

Check original checkout used the owned operation, showed the native unavailability response and kept the original journal state on a separate WEB4 read. The checkout notice uses the same Settings Close as the mounted Subscription popup. Subscription is 39/55 and inventory is 2238/2358. [Checkout recovery evidence](Evidence/OPORTAL_NATIVE_CHECKOUT_RECOVERY_CONTROL_2026-12-06.md)

## 2026-12-06 — Developer Portal device playback

The regular Windows browser played all 15 exact embedded demos and confirmed that the video clocks advanced. Developer Portal is 1084/1160 and inventory is 2237/2359 (975 isolated, 1247 hosted and 15 device). [Playback evidence](Evidence/OPORTAL_DEVICE_DEVELOPER_DEMO_PLAYBACK_2026-12-06.md)

## 2026-12-06 — Developer Portal matrix and remaining resource audit

The complete framework matrix accounts for 814/814 verified source controls. The remaining Developer scope is outside the matrix. Exact public repository and resource-list checks are in CI. [Resource audit](Evidence/OPORTAL_DEVELOPER_REMAINING_RESOURCE_AUDIT_2026-12-06.md)

## 2026-12-06 — native app billing cap and UTC month inputs

The owner opened the actual app billing settings, edited the USD cap and UTC month, and read back both draft values after changing focus. The test restored the originals before the separate native opt-out. Subscription is 38/56 and inventory is 2222/2359 (975 isolated and 1247 hosted). [Native app billing input evidence](Evidence/OPORTAL_NATIVE_APP_OWNER_BILLING_DRAFTS_2026-12-06.md)

## 2026-12-06 — hosted Developer company and community links

The hosted Developer Portal opened the two company sites and the exact Telegram and Discord community controls. Signed-out Chromium confirmed the public destinations, including Telegram’s rendered channel preview. Developer Portal is 1069/1160 and inventory is 2220/2359 (973 isolated and 1247 hosted). [Hosted company and community evidence](Evidence/OPORTAL_HOSTED_DEVELOPER_COMPANY_AND_COMMUNITY_2026-12-06.md)

## 2026-12-06 — reconcile Apply account action

The existing native receipt clicked the normal Apply account action button and independently read back the owned app. This credits the button separately from the specific Create, Edit and Disable actions already evidenced. Subscription Admin is 63/65 and inventory is 2216/2359. Catalogue publication and its reason remain open. [Exact control receipt](Evidence/OPORTAL_NATIVE_ADMIN_APPLY_ACCOUNT_ACTION_2026-12-06.md)

## 2026-12-06 — native WEB6 Pricing editor read and validation

The owned Wizard opened the actual WEB6 Pricing tab, refreshed the saved catalogue, edited the JSON, formatted it, and received native validation of the exact version. Subscription Admin is 62/65 and inventory is 2215/2359 (972 isolated and 1243 hosted). Catalogue publication remains open. [Native Pricing evidence](Evidence/OPORTAL_NATIVE_WEB6_PRICING_EDITOR_2026-12-06.md)

## 2026-12-06 — hosted Developer social footer

Signed-out Chromium opened the exact Developer footer controls for the three YouTube channels and Facebook. It confirmed the public identities and the current case-normalized Facebook path. Developer Portal is 1065/1160 and inventory is 2210/2359 (967 isolated and 1243 hosted). [Hosted social footer evidence](Evidence/OPORTAL_HOSTED_DEVELOPER_SOCIAL_FOOTER_2026-12-06.md)

## 2026-12-06 — native Subscription Admin Escape

The actual Admin popup displayed owned paged records from WEB4. With focus on Invoices, Escape dismissed the popup. Subscription Admin is 57/65 and inventory is 2206/2359 (967 isolated and 1239 hosted). [Native keyboard evidence](Evidence/OPORTAL_NATIVE_SUBSCRIPTION_ADMIN_ESCAPE_2026-12-06.md)

## 2026-12-06 — native app owner overage opt-out

From the normal subscriber Usage popup, the owner clicked Turn off for the exact app. A separate native read returned the disabled setting and its preserved prior cap and terms. The native audit recorded exactly one change attributed to the owner. Subscription is 36/56 and inventory is 2205/2359 (966 isolated and 1239 hosted). [Native app opt-out evidence](Evidence/OPORTAL_NATIVE_APP_OWNER_OVERAGE_OPT_OUT_2026-12-06.md)

## 2026-12-06 — native Plans Try again

The shipping browser clicked Try again, repeated the real WEB4 price-catalogue read and restored focus to the Plans panel as the native unavailable state reappeared. Subscription is 35/56 and inventory is 2204/2359 (965 isolated and 1239 hosted). Published prices remain open. [Native Plans retry evidence](Evidence/OPORTAL_NATIVE_SUBSCRIPTION_PLANS_RETRY_2026-12-06.md)

## 2026-12-06 — native WEB6 Pricing editor remains open

The owned Wizard opened Subscription Admin and received native WEB4 analytics. The Pricing tab timed out before a catalogue response, and the independent native WEB6 check remains unresolved. Existing Admin receipts and the release checklist are unchanged. [Shipping browser attempt](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47617586561) [Independent transport check](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47618486186)

## 2026-12-06 — native invoice paging and four public Developer destinations

The shipping Admin invoice list appended the exact oldest owned void invoice. Hosted Chromium opened the Developer Portal’s exact OASIS source repository, distinct ODOOM Editor ecosystem release, Issues and Discussions controls. Subscription Admin is 56/65, Developer Portal is 1061/1160 and inventory is 2203/2359 (964 isolated and 1239 hosted). [Native invoice paging](Evidence/OPORTAL_NATIVE_ADMIN_INVOICE_PAGINATION_2026-12-06.md) [Hosted Developer links](Evidence/OPORTAL_HOSTED_DEVELOPER_REPOSITORY_AND_FOOTER_2026-12-06.md)

## 2026-12-06 — verified AI and Developer Portal Escape

The isolated AI browser closed the popup with Escape after native WEB6 loaded, and signed-out hosted Chromium dismissed the loaded Developer Portal with Escape. AI is 35/39, Developer Portal is 1057/1160 and inventory is 2198/2359 (963 isolated and 1235 hosted). [Exact keyboard receipts](Evidence/OPORTAL_AI_AND_DEVELOPER_ESCAPE_2026-12-06.md)

## 2026-12-06 — native Subscription Admin list continuation

The shipping browser selected Load more in Subscriptions, Usage and Audit. Each exact continuation came from WEB4 and appended the independently seeded tail record. Subscription Admin is 55/65 and inventory is 2196/2359 (962 isolated and 1234 hosted). [Native paging evidence](Evidence/OPORTAL_NATIVE_ADMIN_LIST_PAGINATION_2026-12-06.md)

## 2026-12-06 — AI draft inputs and exact public release cards

The signed-in browser loaded the real WEB6 model catalogue and independently retained the Chat and Image Generation drafts across tab switches. Hosted Chromium opened the corrected MCP Server release and the direct ODOOM Editor release card. AI is 34/39, Developer Portal is 1056/1160 and inventory is 2193/2359 (959 isolated and 1234 hosted). [Native AI draft evidence](Evidence/OPORTAL_NATIVE_AI_DRAFT_FIELDS_2026-12-06.md) [Hosted release evidence](Evidence/OPORTAL_HOSTED_MCP_AND_EDITOR_RELEASES_2026-12-06.md)

## 2026-12-06 — Developer Portal companion LIVE destinations

The shipping Angular GHN, Vue Noah’s Ark and Svelte Justice League Academy LIVE cards use the three public source repositories. Their intended deployed app destinations remain open and are recorded with the existing DNS and link decisions in ACTIONS-FOR-DAVID.

## 2026-12-06 — Map reaches 60/60

The shipping browser switched from Search back to Nearby and displayed the exact saved native record again. Map is 60/60 and inventory is 2189/2359 (957 isolated and 1232 hosted). [Native Nearby evidence](Evidence/OPORTAL_NATIVE_MAP_TAB_RECEIPT_RECONCILIATION_2026-12-06.md)

## 2026-12-06 — native Admin dead-letter requeue and MCP link fix

The owned Wizard cancelled the first dead-letter reason prompt, then gave a reason for one native requeue. A separate read confirmed pending state, unchanged settlement and the persisted audit. Subscription Admin is 52/65 and inventory is 2188/2359 (956 isolated and 1232 hosted). Portal dev `7ba59a1b38` replaces the stale MCP Server download with the exact official v3.1.2 release. Hosted confirmation is pending. [Native Outboxes proof](Evidence/OPORTAL_NATIVE_ADMIN_OUTBOX_REQUEUE_2026-12-06.md) [Official MCP Server release](https://github.com/NextGenSoftwareUK/OASIS/releases/tag/mcp-v3.1.2)

## 2026-12-06 — reconcile the single Admin publication button

The shipping catalogue editor has one Publish and activate new version button. The generic Publish settings entry described the same action. Subscription Admin is 49/65 and inventory is 2185/2359.

## 2026-12-06 — reconcile native Map tabs and Geo Assets loading

Three accepted browser journeys also prove four separately visible controls. Geo Assets and Load geo assets use the stored GeoNFT catalogue, Visit History reads native WEB4, and Place Visits reads the native cross-app history. The nearby marker is covered by the existing Select map feature action. Map is 59/60 and inventory is 2185/2360. [Mapped browser receipts](Evidence/OPORTAL_NATIVE_MAP_TAB_RECEIPT_RECONCILIATION_2026-12-06.md)

## 2026-12-06 — native NFT collection and verification controls

The browser minted into the exact owned Metaplex collection. Private Agave finalized the mint, collection verification and delivery. Native WEB4 reopened the same collection key. The provider request now carries the three visible verification settings for the default provider. NFT Wallet is 78/85 and inventory is 2181/2361 (949 isolated and 1232 hosted). [Native NFT collection evidence](Evidence/OPORTAL_NATIVE_NFT_COLLECTION_MINT_2026-12-06.md)

## 2026-12-06 — conditional Admin controls inventoried

The shipping Subscription Admin dynamically renders distinct paging buttons for subscriptions, usage and audit. The dead-letter action opens a native reason prompt with a cancel path. All six are tracked separately. Subscription Admin is 49/66 and inventory is 2177/2361. [Dynamic control audit](Evidence/OPORTAL_ADMIN_DYNAMIC_CONTROL_INVENTORY_2026-12-06.md)

## 2026-12-06 — exact Map Search and NFT Mint and Send controls

The shipping Map searched for its exact saved WEB4 location through the Search button and through Enter. The NFT browser submitted six selected Mint and Send settings, finalized delivery on the private validator and independently read the persisted NFT. Map is 55/61, NFT Wallet is 74/85 and inventory is 2177/2355 (945 isolated and 1232 hosted). [Native Map Search](Evidence/OPORTAL_NATIVE_MAP_SEARCH_FORM_2026-12-06.md) [Native NFT settings](Evidence/OPORTAL_NATIVE_NFT_MINT_SEND_SETTINGS_2026-12-06.md)

## 2026-12-06 — inventory the Map Search keyboard shortcut

The shipping Search field submits through Enter as well as the Search button. The inventory adds this separate keyboard action. Map is 51/61 and inventory is 2167/2355 pending its native browser result.

## 2026-12-06 — Developer Portal OpenSea handoff

Hosted Chromium clicked the exact OpenSea card and reached its new-tab URL. The public collection exists, but the browser did not visibly render its collection identity in CI. That action stays open. [Hosted handoff evidence](Evidence/OPORTAL_HOSTED_OPENSEA_BROWSER_HANDOFF_2026-12-06.md)

## 2026-12-06 — native Map older Place Visits

The shipping browser opened Place Visits, read the initial 50 native records and clicked Load older place visits. WEB4 returned the exact oldest saved observation, which the browser appended as the 51st row. Map is 51/60 and inventory is 2167/2354 (935 isolated and 1232 hosted). [Native Places paging evidence](Evidence/OPORTAL_NATIVE_MAP_OLDER_PLACE_VISITS_2026-12-06.md)

## 2026-12-06 — native Subscription Plans tab

The signed-in shipping browser used the exact Plans tab. It rendered the native price catalogue’s unavailable state. Subscription is 34/56 and inventory is 2166/2354 (934 isolated and 1232 hosted). Published plan prices remain open. [Plans tab evidence](Evidence/OPORTAL_NATIVE_SUBSCRIPTION_PLANS_TAB_2026-12-06.md)

## 2026-12-06 — external NFT metadata and exact versioned Developer releases

Native CI saved and reopened the submitted real external NFT metadata URI, and the signed-in NFT Wallet opened its separate public footer destination. Hosted Chromium opened the two exact versioned Developer release links. NFT Wallet is 68/85, Developer Portal is 1054/1160 and inventory is 2165/2354 (933 isolated and 1232 hosted). [Native NFT evidence](Evidence/OPORTAL_NATIVE_NFT_EXTERNAL_METADATA_AND_FOOTER_2026-12-06.md) [Hosted versioned releases](Evidence/OPORTAL_HOSTED_ODOOM_OQUAKE_VERSIONED_LINKS_2026-12-06.md)

## 2026-12-06 — separately track published plan prices

The older readiness receipt read the current Free subscription, already covered by the My Subscription action. The distinct price-catalogue read still needs the approved isolated Stripe test setup. Subscription is 33/56 and inventory is 2161/2354. [Native current-plan evidence](OPORTAL_PLAN_READINESS_2026-12-01.md)

## 2026-12-06 — WEB6 Image Generation controls and NFT admission check

The signed-in browser verified the actual Image Generation tab, model selector and size selector, including the retained selection after revisiting the tab. Native NFT Mint rejected the on-chain metadata provider under the current preparation policy. The owner action records the required profile decision. AI is 32/39 and the inventory is 2162/2354 (932 isolated and 1230 hosted). [Image controls](Evidence/OPORTAL_NATIVE_AI_IMAGE_FORM_CONTROLS_2026-12-06.md)

## 2026-12-06 — Place GeoNFT dismiss controls, Developer Flight Map and ODAO

Close and Cancel each dismissed the actual Place form and left the native catalogue empty before the intended single placement. Signed-out hosted Chromium opened the exact Flight Map and ODAO links and matched both destinations. NFT Wallet is 66/85, Developer Portal is 1052/1160 and inventory is 2159/2354 (929 isolated and 1230 hosted). [Place form evidence](Evidence/OPORTAL_NATIVE_NFT_PLACE_FORM_DISMISSALS_2026-12-06.md) [Hosted public links](Evidence/OPORTAL_HOSTED_DEVELOPER_FLIGHTMAP_AND_ODAO_2026-12-06.md)

## 2026-12-06 — Settings reset email delivery remains open

The real native acknowledgement and persisted reset token establish issuance. Delivery was disabled in that runner. The visible email action remains open until its approved owned inbox can receive and open the reset link. Settings is 34/36 and inventory is 2155/2354. [Native issuance evidence](Evidence/OPORTAL_ISOLATED_SETTINGS_RECOVERY_AND_SUBSCRIPTION_2026-12-06.md)

## 2026-12-06 — native app-owner settings and hosted public gallery links

The browser saved all six exact app-owner preference controls and independently read their persisted values from native WEB4. Two hosted Developer Portal links opened the intended public campaign and gallery. Subscription is 34/56, Developer Portal is 1050/1160 and inventory is 2156/2354 (928 isolated and 1228 hosted). [App settings evidence](Evidence/OPORTAL_NATIVE_SUBSCRIBER_APP_FIELDS_2026-12-06.md) [Hosted gallery evidence](Evidence/OPORTAL_HOSTED_DEVELOPER_GALLERY_LINKS_2026-12-06.md)

## 2026-12-06 — native Map older visits

The browser loaded the exact oldest native visit after the initial 50, rendered its distinct saved location and hid the paging control. Map is 50/60 and the inventory is 2148/2354 (922 isolated and 1226 hosted). [Map history evidence](Evidence/OPORTAL_NATIVE_MAP_OLDER_VISITS_2026-12-06.md)

## 2026-12-06 — conditional subscriber app-owner fields inventoried

The subscription app-owner panel generates six separate settings inputs and seven additional billing actions. The inventory names both existing billing submissions as displayed and tracks the generated actions individually. Subscription is 28/56 and inventory is 2147/2354 before the new checks.

## 2026-12-06 — exact subscriber Copy and mounted Close controls

MCP Server has one Copy button for the current avatar access token. The Subscription content mounts inside Settings and uses its actual Close button. Removed the duplicated clipboard label and the unmounted shell Close, keeping both native receipts. Subscription is 28/43 and the inventory is 2147/2341. [Subscriber control audit](Evidence/OPORTAL_SUBSCRIBER_COPY_AND_MOUNT_CLOSE_AUDIT_2026-12-06.md)

## 2026-12-06 — native Map GeoNFT marker details

The shipping map opened the real WebGL marker and showed the exact placement ID independently read from native WEB4. Map is 49/60 and the inventory is 2147/2343 (921 isolated and 1226 hosted). [Map GeoNFT marker evidence](Evidence/OPORTAL_NATIVE_MAP_GEONFT_MARKER_2026-12-06.md)

## 2026-12-06 — native Developer Portal Subscription Plans handoff

The exact Developer Portal link opened the real subscriber Plans view. The visible fallback after native price unavailability loaded the exact owned Free plan. Developer Portal is 1048/1160 and the inventory is 2146/2343 (920 isolated and 1226 hosted). [Native handoff evidence](Evidence/OPORTAL_NATIVE_DEVELOPER_SUBSCRIPTION_HANDOFF_2026-12-06.md)

## 2026-12-06 — native My Subscription list Retry

After a real native refusal, Retry subscriptions restored and rendered the exact previously read Free subscription. Subscription is 28/45. Inventory is 2145/2343 (919 isolated and 1226 hosted). [Subscriber list Retry evidence](Evidence/OPORTAL_NATIVE_SUBSCRIBER_LIST_RETRY_2026-12-06.md)

## 2026-12-06 — subscriber list Retry inventoried

The My Subscription panel creates its own Retry subscriptions button if the native list request fails. Added the distinct action before testing. Subscription is 27/45 and the inventory is 2144/2343.

## 2026-12-06 — exact Map and HyperDrive Close controls

The browser receipts already use each popup’s single Close button. Reconciled the duplicate generic dismissal entries and retained the shared Escape and backdrop checks. Map is 48/60, HyperDrive is 27/30 and the inventory is 2144/2342. [Close control evidence](Evidence/OPORTAL_MAP_AND_HYPERDRIVE_CLOSE_AUDIT_2026-12-06.md)

## 2026-12-06 — native NFT delivery by avatar identity

The release image passed the exact username recipient mode and field in Send and all three avatar recipient fields in Mint. In each case real Agave and independent WEB4 reads matched the intended owned avatar and finalized token holding. NFT Wallet is 64/85 and the inventory is 2144/2344 (918 isolated and 1226 hosted). [Avatar recipient evidence](Evidence/OPORTAL_NATIVE_NFT_AVATAR_RECIPIENTS_2026-12-06.md)

## 2026-12-06 — native NFT Last Sale Copy

The isolated browser copied the exact saved Last Sale transaction after independently reading the archived public Solana sale. All six NFT detail Copy controls now have accepted receipts. NFT Wallet is 59/85 and the inventory is 2139/2344 (913 isolated and 1226 hosted). [Last Sale Copy evidence](Evidence/OPORTAL_NATIVE_NFT_LAST_SALE_COPY_2026-12-06.md)

## 2026-12-06 — hosted demo playback owner action

The signed-out CI browser loaded the fifteen real embeds and received successful player asset and data responses. None exposed the normal Play control. The owner action records the need for supported public embeds or an approved playback environment. Hosted playback remains 0/15. [Hosted evidence](Evidence/OPORTAL_HOSTED_DEMO_PLAYER_STATUS_2026-12-06.md)

## 2026-12-06 — Settings tabs, subscriber fallback and Map device-location action

Both exact Settings tabs opened over native WEB4. The real no-price response exposed View My Subscriptions, which loaded the owned Free plan. Settings is 35/36 after using the exact name of its single already verified Close. Subscription is 27/44. Use my location populated owned test-device coordinates and loaded the exact persisted nearby map record in isolated browser CI. Map is 48/61 and the inventory is 2138/2344 (912 isolated and 1226 hosted). [Settings and subscription fallback evidence](Evidence/OPORTAL_NATIVE_SETTINGS_TABS_AND_SUBSCRIPTION_FALLBACK_2026-12-06.md) [Map location evidence](Evidence/OPORTAL_NATIVE_MAP_BROWSER_LOCATION_2026-12-06.md)

## 2026-12-06 — native Settings authenticator status retry

The browser retried a real WEB4 authenticator status refusal and rendered the native status for the signed-in avatar. Settings is 33/37 and the inventory is 2134/2345 (908 isolated and 1226 hosted). [Authenticator status retry evidence](Evidence/OPORTAL_NATIVE_SETTINGS_MFA_STATUS_RETRY_2026-12-06.md)

## 2026-12-06 — subscriber plan fallback controls inventoried

The Plans panel shows Try again and View My Subscriptions when the native price catalogue is unavailable. Both exact controls are listed. The catalogue still needs the approved isolated Stripe test setup. Subscription is 26/44 and the inventory is 2133/2345.

## 2026-12-06 — exact Settings history recovery controls

The accepted native browser clicked both conditional Reload buttons and independently read their stored states. Replacing the generic history entry with Reload sealing setting and Reload retention setting brings Settings to 32/37 and the inventory to 2133/2344 (907 isolated and 1226 hosted). [History Reload evidence](Evidence/OPORTAL_NATIVE_SETTINGS_HISTORY_RELOAD_2026-12-06.md)

## 2026-12-06 — Settings company link inventory correction

Settings Account has one NextGen Software link. The duplicate inventory entry appeared when mapping the earlier exact native browser receipt. The working link keeps its credit. Settings is 31/36 and the inventory is 2132/2343. [Company link evidence](Evidence/OPORTAL_SETTINGS_PUBLIC_COMPANY_LINK_2026-12-06.md)

## 2026-12-06 — all shipping Messaging actions reconciled

The single Close button carries the existing native dismissal receipt. Removing its duplicate generic label and tracing all remaining actions to native receipts brings Messaging to 25/25 and the inventory to 2132/2344 (906 isolated and 1226 hosted). [Messaging action index](Evidence/OPORTAL_NATIVE_MESSAGING_ACTION_INDEX_2026-12-06.md)

## 2026-12-06 — native Direct Messages Retry

The shipping browser retried an actual native WEB4 refusal against the same message ID. The authorized recipient independently read the message exactly once. Messaging is 24/26 and the inventory is 2131/2345 (905 isolated and 1226 hosted). [Direct Messages Retry evidence](Evidence/OPORTAL_NATIVE_DIRECT_MESSAGE_RETRY_2026-12-06.md)

## 2026-12-06 — native NFT details JSON and finalized Send memo

View JSON read the exact authorized native metadata record and rendered its saved contents. The Send memo matched the actual SPL Memo instruction in a finalized private Agave transaction. NFT Wallet is 58/85 and the inventory is 2130/2345 (904 isolated and 1226 hosted). [Native View JSON evidence](Evidence/OPORTAL_NATIVE_NFT_VIEW_JSON_2026-12-06.md) [Native Send evidence](Evidence/OPORTAL_NATIVE_NFT_SEND_WALLET_2026-12-06.md)

## 2026-12-06 — Solana NFT wallet fixes promoted

Development includes the exact CI-qualified native wallet-recipient controller and legacy Metaplex mint delivery changes. The shipped portal dev build already supplies the native minter identity and the Metaplex title limit. [Development wallet and mint fix](https://github.com/NextGenSoftwareUK/OASIS/commit/5d093272752216ca73b3e1d33d85485884ef4d5e)

## 2026-12-06 — Developer Portal embeds and native NFT avatar lookup

Hosted signed-out CI opened all 15 exact video frames. The players did not expose playback controls, so all 15 playback actions remain open. Native CI finalized NFT delivery to both a wallet address and an avatar username using the metered-directory candidate. A fresh packaged build will replay that candidate with the Core baseline currently pinned by Development. [Hosted demo evidence](Evidence/OPORTAL_HOSTED_DEMO_PLAYER_STATUS_2026-12-06.md) [Native username delivery CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47608268375)

## 2026-12-06 — native NFT Send to an explicit wallet

The shipping Send form delivered the owned NFT to the exact wallet on private Agave. The browser confirmed that Cancel and Close left the ledger untouched before entering the same native token and sending it. NFT Wallet is 56/85 and the inventory is 2128/2345 (902 isolated and 1226 hosted). The Memo field still needs an independent persisted read. [Native NFT Send evidence](Evidence/OPORTAL_NATIVE_NFT_SEND_WALLET_2026-12-06.md)

## 2026-12-06 — native NFT Mint metadata and exact detail clipboard values

Native browser CI verified six persisted Mint form inputs and five detail Copy controls. NFT Wallet is 47/85 and the inventory is 2119/2345 (893 isolated and 1226 hosted). A separate native WEB6 completion returned 503 from the unconfigured provider before the consent notice could be reached. The existing owner action now includes the consent and billing settings link. [NFT Mint and clipboard evidence](Evidence/OPORTAL_NATIVE_NFT_MINT_FIELDS_AND_COPY_2026-12-06.md)

## 2026-12-06 — native NFT mint and delivery to both wallet choices

Independent real Agave and Metaplex CI runs passed My default wallet and an explicitly entered wallet address. Each browser reopened the stored WEB4 metadata and independently verified the finalized recipient account. Fourteen new controls bring NFT Wallet to 36/85 and the inventory to 2108/2345 (882 isolated and 1226 hosted). [Native NFT Mint evidence](Evidence/OPORTAL_ISOLATED_NATIVE_NFT_MINT_WALLET_DELIVERY_2026-12-06.md)

## 2026-12-06 — inventory NFT detail Copy buttons

The detail panel exposes six separately rendered Copy buttons when the corresponding native values are present. Added the mint, send, token, collection, owner wallet and last sale values. NFT Wallet is 22/85 and the inventory is 2094/2345 before native clipboard verification.

## 2026-12-06 — native review of unfinished checkouts

The accepted native browser run clicked Review unfinished checkouts and matched the exact owned Bronze journal record. Subscription is 26/43 and the inventory is 2094/2339 (868 isolated and 1226 hosted). Stripe reconciliation remains pending. [Journal browser evidence](OPORTAL_CHECKOUT_JOURNAL_2026-11-29.md)

## 2026-12-06 — native WEB6 Chat model picker and Subscriber MCP help links

Chat selected and refreshed the model picker against native WEB6 and the owned Bronze entitlement in WEB4. The signed-in Subscriber MCP tab opened both exact public help destinations. OASIS AI is 29/39, Subscription is 25/43 and the inventory is 2093/2339 (867 isolated and 1226 hosted). [WEB6 Chat browser evidence](Evidence/OPORTAL_ISOLATED_WEB6_CHAT_MODEL_PICKER_2026-12-06.md) [Subscriber MCP link evidence](Evidence/OPORTAL_SUBSCRIBER_MCP_PUBLIC_HELP_LINKS_2026-12-06.md)

## 2026-12-06 — NextGen Software link from signed-in Settings

The authenticated Settings page opened the exact public company homepage in a new tab. Settings is 31/37 and inventory is 2088/2339 (862 isolated and 1226 hosted). [Settings company link evidence](Evidence/OPORTAL_SETTINGS_PUBLIC_COMPANY_LINK_2026-12-06.md)

## 2026-12-06 — Settings visible Security and Preferences controls

Removed seven generic aliases for authenticator controls, account closure review and automatically saved preferences. The account closure review had already earned a duplicate credit. Settings is 30/36 and the inventory is 2087/2338 (861 isolated and 1226 hosted). [Settings control audit](Evidence/OPORTAL_SETTINGS_VISIBLE_SECURITY_CONTROLS_AUDIT_2026-12-06.md)

## 2026-12-06 — native subscriber warning preference controls

The subscriber used the warning mode, thresholds and email preference fields and saw the same values after a fresh native read and browser reload. The inventory lists those three inputs and the separate email command that appears when enabled. Subscription is 23/43 and the inventory is 2088/2345 (862 isolated and 1226 hosted). [Subscriber warning preference evidence](Evidence/OPORTAL_ISOLATED_SUBSCRIBER_WARNING_PREFERENCES_2026-12-06.md)

## 2026-12-06 — Developer Portal embedded demo inventory

Added the 15 shipping Demo Videos players, each identified by its frame title and exact video source. Developer Portal is 1047/1160 and inventory is 2085/2341. The first hosted CI run could not activate any of the players. Playback remains unverified. [Hosted browser receipts](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47605638501)

## 2026-12-06 — explicit Subscription Admin key clear

The owned Wizard used Clear key from this view. The panel hid and cleared both the key field and app label. Subscription Admin is 49/60 and the inventory is 2085/2326 (859 isolated and 1226 hosted). [Native Admin evidence](Evidence/OPORTAL_ISOLATED_ADMIN_APP_EDIT_AND_COPY_2026-12-06.md)

## 2026-12-06 — Map GPX controls reconciled

The Map has one GPX file input that imports the selected track and no GPX export control. The audit keeps the verified import once. Map is 47/61 and the inventory is 2084/2326 (858 isolated and 1226 hosted). [Map GPX control audit](Evidence/OPORTAL_MAP_GPX_CONTROL_AUDIT_2026-12-06.md)

## 2026-12-06 — Subscription Admin app editing and one-time key copy

The owned Wizard copied the key issued on creation and changed app plan, pooled quota and the per-user plan. The explicit account list Refresh confirmed the exact saved values. Five controls bring Subscription Admin to 48/60 and inventory to 2085/2328 (859 isolated and 1226 hosted). [Native Admin app edit evidence](Evidence/OPORTAL_ISOLATED_ADMIN_APP_EDIT_AND_COPY_2026-12-06.md)

## 2026-12-06 — native HyperDrive Overview and Usage warning dismissal

HyperDrive rendered the exact native provider cards and reread status and metrics through Overview Refresh. The signed-in Usage warning matched the native WEB4 response, dismissed and stayed dismissed after reload. HyperDrive is 27/31, shared controls are 7/7 and the inventory is 2080/2328 (854 isolated and 1226 hosted). [HyperDrive Overview evidence](Evidence/OPORTAL_ISOLATED_HYPERDRIVE_OVERVIEW_2026-12-06.md) [Usage warning evidence](Evidence/OPORTAL_ISOLATED_USAGE_WARNING_DISMISSAL_2026-12-06.md)

## 2026-12-06 — NFT mint delivery defaults

OPORTAL dev `a4e50c12acb66feb74a92d4c7bdc0ae49c23060b` now sends the signed-in avatar ID for My default wallet and includes only the selected recipient. Portal `78a3965` also validates the native 32-byte Solana title limit before submission. [Metaplex metadata program](https://github.com/metaplex-foundation/mpl-token-metadata/blob/main/programs/token-metadata/program/src/state/metadata.rs) The dev alias serves the updated form and script. A private native Mint run exposed a separate Solana delivery request that passed the mint address in the legacy source field. The corrected packaged candidate is building in CI. NFT Wallet remains 22/79 pending native mint and delivery readback.

## 2026-12-06 — native Map Stats tab

The Stats tab refreshed the native WEB4 aggregate. Both rendered counts matched an independent authenticated read and the popup closed through its standard control. Map is 48/63 and the inventory is 2077/2327 (851 isolated and 1226 hosted). [Native Map Stats evidence](Evidence/OPORTAL_ISOLATED_MAP_STATS_TAB_2026-12-06.md)

## 2026-12-06 — signed-in Usage warning inventory

The native Usage warning has its own Dismiss control. The guest beta banner remains credited in the header row. Shared controls are 6/7 and the inventory is 2076/2327 (850 isolated and 1226 hosted) while native verification runs. [Shared control audit](Evidence/OPORTAL_SHARED_CONTROL_INVENTORY_AUDIT_2026-12-06.md)

## 2026-12-06 — native Direct Messages composer and conversation list

The browser used the direct recipient and message fields, started a direct conversation, submitted it, and read the exact saved message from the recipient account. At mobile width it used Back to conversations and reopened the same thread. Four new controls bring Messaging to 23/26 and the inventory to 2076/2326 (850 isolated and 1226 hosted). [Direct Messaging evidence](Evidence/OPORTAL_ISOLATED_DIRECT_MESSAGING_COMPOSER_2026-12-06.md)

## 2026-12-06 — native subscriber Usage read and opt-out

Mapped the native Usage response and Disable future overages to existing isolated browser CI. The opt-out persisted on an independent WEB4 read. Subscription is 20/39 and the inventory is 2072/2324 (846 isolated and 1226 hosted). [Subscriber Usage evidence](Evidence/OPORTAL_ISOLATED_SUBSCRIBER_USAGE_READ_AND_OPT_OUT_2026-12-06.md)

## 2026-12-06 — HyperDrive visible routing and delivery controls

The shipping HyperDrive popup is 25/30. The six routing fields, Save routing preferences and Load scope already represent their form actions. Delivery rows show detail directly in the Sync deliveries list. The inventory is 2070/2324 (844 isolated and 1226 hosted). [HyperDrive control audit](Evidence/OPORTAL_HYPERDRIVE_VISIBLE_CONTROLS_AUDIT_2026-12-06.md)

## 2026-12-06 — signed-out landing social links

Hosted CI attempted the three exact X profile links. Each browser check timed out before the public account identity was verified. The landing page remains 104/108. The owner action requests the preferred anonymous destinations. [Browser evidence](Evidence/OPORTAL_HOSTED_LANDING_X_PROFILES_2026-12-06.md)

## 2026-12-06 — public Developer Portal GitHub resources

The hosted browser opened all seven exact public documentation and source links. Developer Portal is 1047/1145 and inventory is 2070/2328 (844 isolated and 1226 hosted). The STARNET repository and SDK destinations still await the publishing decision in ACTIONS-FOR-DAVID.md. [Hosted GitHub resources](Evidence/OPORTAL_HOSTED_PUBLIC_GITHUB_RESOURCES_2026-12-06.md)

## 2026-12-06 — shared control inventory audit

The signed-in account menu qualified through native WEB4 CI. Shared controls are 6/6. Sign out, warning dismissal, menu style and browser confirmations are listed with their actual surfaces. The inventory is 2063/2328 (844 isolated and 1219 hosted). [Shared control audit](Evidence/OPORTAL_SHARED_CONTROL_INVENTORY_AUDIT_2026-12-06.md)

## 2026-12-06 — repeated hosted resource links

All ten controls across the five repeated Developer Portal link labels opened the exact destination. Five previously uncredited controls bring Developer Portal to 1040/1145. The inventory is 2062/2333 (843 isolated and 1219 hosted). [Repeated resource links](Evidence/OPORTAL_HOSTED_REPEATED_RESOURCE_LINKS_2026-12-06.md)

## 2026-12-06 — native ONODE lifecycle and hosted framework cells

The ONODE popup reached 27/27 after the registered node and an individual service each passed Start, Stop and Restart on the owned native supervisor. The hosted browser opened 141 exact framework cells across 33 destinations. This added 108 separate controls and brought Developer Portal to 1035/1145. The responsive account, mobile drawer and modal backdrop received additional isolated evidence. The inventory is 2057/2333 (843 isolated and 1214 hosted). [Framework cell evidence](Evidence/OPORTAL_HOSTED_SHARED_FRAMEWORK_CELL_LINKS_2026-12-06.md) [Native ONODE evidence](Evidence/OPORTAL_ISOLATED_ONODE_LIFECYCLE_2026-12-06.md) [Responsive controls evidence](Evidence/OPORTAL_ISOLATED_SHARED_RESPONSIVE_CONTROLS_2026-12-06.md)

## 2026-12-06 — native subscriber app switching and visible Developer Portal resources

Subscription reached 18/39 after the browser opened two native owned apps and independently verified which app settings changed. The Developer Portal inventory now lists both instances of five repeated resource links and uses actual framework cells for links also present in the hidden reference list. The audited inventory is 1943/2333 (837 isolated and 1106 hosted). [Subscriber evidence](Evidence/OPORTAL_ISOLATED_SUBSCRIBER_APP_SWITCH_2026-12-06.md) [Resource audit](Evidence/OPORTAL_VISIBLE_DEVELOPER_RESOURCES_AUDIT_2026-12-06.md)

## 2026-12-06 — rendered matrix, Chat, Map and subscriber Usage inventory

Distinct framework cells now carry their component and framework names. This lists 108 separately clickable controls that shared one of 33 previously counted source destinations. The audit also reconciled five duplicate or absent actions in Messaging, Map and subscriber Usage. The verified count stays at 1942 against 2362 listed controls. [Audit evidence](Evidence/OPORTAL_SHIPPING_MATRIX_AND_ACTION_AUDIT_2026-12-06.md)

## 2026-12-06 — hosted Developer Portal component names and native Admin app ownership

Developer Portal reached 927/1066 after the remaining 97 component-name controls opened their exact public source files. Subscription Admin reached 43/60 after the native app and avatar date range and usage controls rendered real ledger activity and the app owner change persisted for the recipient. Inventory is 1942/2259 (836 isolated and 1106 hosted). [Hosted link evidence](Evidence/OPORTAL_HOSTED_COMPONENT_NAME_LINKS_REMAINING_2026-12-06.md) [Native Admin evidence](Evidence/OPORTAL_ISOLATED_ADMIN_APP_USAGE_AND_OWNERS_2026-12-06.md)

## 2026-12-06 — native HyperDrive application policy and hosted Developer Portal component names

HyperDrive reached 25/34 after the browser loaded the exact app scope, persisted Hybrid materialization, and reset the app to its independently confirmed avatar policy. Developer Portal reached 830/1066 after 17 distinct Auth and Avatar component-name links opened their exact source files in the hosted browser. Inventory is 1835/2259 (826 isolated and 1009 hosted). [HyperDrive evidence](Evidence/OPORTAL_ISOLATED_HYPERDRIVE_APP_STORAGE_2026-12-06.md) [Hosted component links](Evidence/OPORTAL_HOSTED_COMPONENT_NAME_LINKS_AUTH_AND_AVATAR_2026-12-06.md)

## 2026-12-06 — native Map saved route pagination

Map reached 47/64 after the browser appended and opened the exact 51st private route returned by the native saved-route list. Inventory is 1813/2258 (821 isolated and 992 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_MAP_SAVED_ROUTE_PAGINATION_2026-12-06.md)

## 2026-12-06 — native WEB6 Reasoning Network dispatch

AI reached 26/39. The task text, task category and Dispatch Task control reached the exact selected native agent and the browser rendered the completed local inference result. Inventory is 1812/2258 (820 isolated and 992 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_WEB6_REASONING_DISPATCH_2026-12-06.md)

## 2026-12-06 — native Settings session revocation

Settings reached 31/43. The browser refreshed native sign-in records, revoked one selected credential while keeping its current credential active, and signed out all previously issued sessions. A fresh sign-in independently confirmed the exact earlier credentials were inactive. Inventory is 1809/2258 (817 isolated and 992 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_SETTINGS_SESSION_REVOCATION_2026-12-06.md)

## 2026-12-06 — shipping NFT and Settings inventory reconciliation

The NFT Wallet has 22/79 shipping controls. The separate Place Geo-NFT submit button has accepted native evidence. Individual form, link and dismissal controls are now listed. Settings has 28/43 after removing one duplicate and the inventory entry for an account-closure confirmation control. Inventory is 1806/2258 (814 isolated and 992 hosted). [Evidence](Evidence/OPORTAL_SHIPPING_SETTINGS_NFT_INVENTORY_2026-12-06.md)

## 2026-12-06 — native WEB5 Zome search and ONODE provider routing

Global Search reached 15/15. The integrated WEB5 run created a typed Zome and found both typed and legacy Zomes under the Zomes and All filters. ONODE reached 21/27 after persisting Include, both priority directions and Remove in the selected supervisor policy. Inventory is 1805/2246 (813 isolated and 992 hosted). [WEB5 evidence](Evidence/OPORTAL_ISOLATED_WEB5_ZOME_STORAGE_SEARCH_2026-12-06.md) [ONODE evidence](Evidence/OPORTAL_ISOLATED_ONODE_PROVIDER_ROUTING_2026-12-06.md)

## 2026-12-06 — native MapLibre layer and pointer controls

Map reached 46/64. The shipping map fitted and opened the exact saved pin, all six visible controls changed the corresponding MapLibre layer, and pointer pan and zoom changed the viewport. The duplicate generic layer-visibility entry was removed. Inventory is 1799/2246 (807 isolated and 992 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_MAP_RENDERER_INTERACTIONS_2026-12-06.md)

## 2026-12-06 — native Wallet token pagination

Wallet reached 23/23. Show more tokens appended the exact 51st persisted asset after WEB4 returned SOL and 50 minted SPL tokens from the private validator. The breadth inventory is 1789/2247 (797 isolated and 992 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_WALLET_MORE_TOKENS_2026-12-06.md)

## 2026-12-06 — native Subscription Admin analytics and ledger tabs

Subscription Admin reached 33/60. Wizard analytics honored both dates, the native Usage, Audit and USD Overages views matched their returned rows, and Outboxes refreshed with the selected state. The existing Audit entry now represents the billing audit read, and the separate outbox Refresh control is listed. Inventory is 1788/2247 (796 isolated and 992 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_ADMIN_ANALYTICS_AND_LEDGER_TABS_2026-12-06.md)

## 2026-12-06 — native older Wallet activity

Wallet reached 22/23 after displaying 50 finalized signatures and appending the exact 51st from native WEB4 using the private validator’s cursor. Inventory is 1778/2247 (786 isolated and 992 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_WALLET_OLDER_ACTIVITY_2026-12-06.md)

## 2026-12-06 — native Settings recovery and subscription handoffs

Settings reached 28/45. The browser opened the terms, issued a new native reset token for the isolated avatar and opened both authenticated subscription destinations. The duplicate reset action was removed from the inventory. Overall inventory is 1777/2247 (785 isolated and 992 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_SETTINGS_RECOVERY_AND_SUBSCRIPTION_2026-12-06.md)

## 2026-12-06 — private Wallet transfer and native GeoNFT placement

Wallet reached 21/23. The browser sent and confirmed one test-lamport transfer on a private validator and verified the exact finalized receipt and balances. NFT Wallet reached 21/65 after an owned NFT placement persisted the exact coordinates and spawn settings, then rendered in Geo-NFTs. Inventory is 1773/2248 (781 isolated and 992 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_WALLET_TRANSFER_AND_GEONFT_2026-12-06.md)

## 2026-12-06 — hosted Developer Portal matrix source links

Edge opened eight exact source files from the public development alias. The React and Next.js Avatar Profile cells now point to their entry files. Developer Portal is 813/1066 and inventory is 1763/2248 (771 isolated and 992 hosted). [Evidence](Evidence/OPORTAL_HOSTED_MATRIX_AVATAR_AND_SOURCE_LINKS_2026-12-06.md)

## 2026-12-06 — native Map sharing and Messaging history

Map reached 36/65 after the browser saved route sharing, a second avatar reread it, and the exact copied link and saved-list entry both reopened the native record. Messaging reached 19/27 after a native active-session refresh and appending the 51st persisted chat message. Inventory is 1755/2248 (771 isolated and 984 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_MAP_SHARING_AND_CHAT_HISTORY_2026-12-06.md)

## 2026-12-06 — native Wallet portfolio and WEB6 reasoning agent catalogue

Wallet reached 19/23 after Portfolio, wallet selection, balance, and finalized history passed against a private Solana validator. AI reached 23/39 after the browser opened Reasoning Network, refreshed a saved agent and selected its exact native ID. Inventory is 1750/2248 (766 isolated and 984 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_WALLET_AND_REASONING_AGENTS_2026-12-06.md)

## 2026-12-06 — Games launch and publishing guide

Games reached 11/11. The native WEB5 catalogue returned the published launch URL. The browser opened and closed the exact game details, opened that stored URL and loaded the public STARNET CLI guide. Inventory is 1743/2248 (759 isolated and 984 hosted). [Evidence](Evidence/OPORTAL_GAMES_DETAIL_AND_LAUNCH_2026-12-06.md)

## 2026-12-06 — native HyperDrive routing preferences

All six personal routing fields saved together and reloaded from WEB4. Reconciled earlier isolated receipts for Failover, Replication, Load balancing, Sync deliveries and the storage mode control. HyperDrive is 20/33 and inventory is 1740/2248 (757 isolated and 983 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_HYPERDRIVE_ROUTING_FIELDS_2026-12-06.md)

## 2026-12-06 — native ONET peers and ONODE panels

ONET reached 18/18 after a signed broadcast, connection and persisted peer readback. ONODE reached 16/27 after seven native panels, Clear, Refresh, live status and the HyperDrive handoff. Inventory is 1728/2248 (745 isolated and 983 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_ONET_PEERS_AND_ONODE_PANELS_2026-12-06.md)

## 2026-12-06 — isolated Designer, Smart Bricks, OAPP tools and Settings

All 48 direct links now have receipts. Holon Designer exported and reread its exact schema. Smart Bricks used both native filters and opened the stored detail. OAPP Map and Launcher verified their saved WEB5 records and remaining controls. Settings saved the retention days and refreshed native sign-in records. Inventory is 1714/2248 (731 isolated and 983 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_DESIGNER_SMART_BRICKS_OAPP_AND_SETTINGS_2026-12-06.md)

## 2026-12-06 — hosted npm package rendering

Regular Edge rendered the exact package heading and Readme for all 14 published OASIS npm packages. Earlier hosted click receipts confirm that all 26 Developer Portal links and seven landing-page links open these exact destinations. Developer Portal is 805/1066, the landing page is 104/108, and inventory is 1691/2255 (708 isolated and 983 hosted). [Evidence](Evidence/OPORTAL_HOSTED_NPM_PACKAGE_RENDERING_2026-12-06.md)

## 2026-12-06 — isolated Competition paging

Competition showed the first 50 saved ranks. Load more requested native WEB5 offset 50 and appended the exact final rank. The portal kept the original rows and hid Load more after the last page. Competition is 12/12 and inventory is 1658/2255 (708 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_COMPETITION_PAGING_2026-12-06.md)

## 2026-12-06 — isolated Smart Bricks direct route

The native WEB5 catalogue and the shipping direct /holon-browser route returned the exact saved Smart Brick. The visible detail showed both its stored ID and its STARNET ID. Deep links are 47/48 and inventory is 1657/2255 (707 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_HOLON_BROWSER_DIRECT_2026-12-06.md)

## 2026-12-06 — isolated ONET controls

The shipping ONET popup displayed native network status, statistics and topology. The browser selected all four tabs, reread the status with Refresh, entered peer ID and address and broadcast text, and closed with Escape. Owned WEB4 start and stop persisted in the independent status reads. ONET is 15/18 and inventory is 1656/2255 (706 isolated and 950 hosted). The remaining Connect, Disconnect and Broadcast actions need an owned native peer. [Evidence](Evidence/OPORTAL_ISOLATED_ONET_CONTROLS_2026-12-06.md)

## 2026-12-06 — isolated Avatar route alias

The signed-in browser followed the shipping /avatar redirect rule to /avatar-popup and loaded the exact owned profile from native WEB4. Deep links are 46/48 and the inventory is 1648/2260 (698 isolated and 950 hosted). Production promotion remains listed under David’s owner actions. [Evidence](Evidence/OPORTAL_ISOLATED_AVATAR_ALIAS_2026-12-06.md)

## 2026-12-06 — isolated Games entry points and Activity Feed controls

Grouped World opened Games and the Game submenu with exact ODOOM, OQUAKE and StarCraft 2 filters. Direct Games exercised all three native WEB5 tabs, title filtering, and Refresh. Activity Feed reread its owned native entries, switched on live updates, paused them, and closed with Escape. Grouped sidebar is 59/60, Games is 8/11, Activity Feed is 8/8 and deep links are 45/48. Inventory is 1647/2260 (697 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_GAMES_ROUTES_AND_ACTIVITY_FEED_2026-12-06.md)

## 2026-12-06 — isolated NFT collections, Search, ONODE and MCP shortcut

Expanded NFT collections opened the correct saved token details and returned to the collection list. The direct Search route rendered the persisted avatar. The direct ONODE route used the required Wizard session and matched the native discovery options. Developer Portal opened MCP configuration for the signed-in session and the clipboard matched the current key before cleanup. NFT Wallet is 13/65, Developer Portal is 779/1066 and deep links are 44/48. The inventory is 1634/2263 (684 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_NFT_COLLECTION_SEARCH_ONODE_MCP_2026-12-06.md)

## 2026-12-06 — isolated Migration, Social Graph and Global Search

Provider Migration copied an owned root and its child from MongoDB to SQLite. The portal showed the source and destination, independent loads matched both graphs, and Escape closed the result. Social Graph appended the exact second contact from the second native message page. Refresh reread the first page and Escape closed the graph. Direct Global Search returned the exact saved WEB5 celestial body and holon. Provider Migration is 10/10, Social Graph is 6/6 and deep links are 42/48. The inventory is 1628/2262 (678 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_MIGRATION_SOCIAL_GRAPH_GLOBAL_SEARCH_2026-12-06.md)

## 2026-12-06 — isolated Holon Diff and standalone password recovery

Both native Holon Diff comparisons loaded the exact saved versions and verified seals using their stored IDs. The standalone forgot form now shows the native acknowledgement. The browser consumed the saved reset token, signed in with the new password, and confirmed WEB4 refused the old password. Holon Diff is 8/8, standalone forgot is 4/4, and deep links are 40/48. The inventory is 1619/2271 (669 isolated and 950 hosted). The Holon Diff table removes duplicate descriptions of the same input, selectors, Compare and Close. [Evidence](Evidence/OPORTAL_ISOLATED_HOLON_DIFF_AND_STANDALONE_RECOVERY_2026-12-06.md)

## 2026-12-05 — isolated Subscription Admin and OAPP Map routes

The authenticated /admin route opened as the owned Wizard and granted Bronze to the owned avatar. Its readback and isolated audit matched the saved grant. The /oapp-map route displayed an owned WEB5 application and returned its exact identity on Refresh. The browser also exercised Filter and Reset. Deep links are 39/48, OAPP Map is 6/11, and inventory is 1612/2276 (662 isolated and 950 hosted). The filter field represents the previously duplicated Filter dependency graph entry. [Evidence](Evidence/OPORTAL_ISOLATED_ADMIN_AND_OAPP_MAP_ROUTES_2026-12-05.md)

## 2026-12-05 — isolated Social Graph direct route

The authenticated shipping /social-graph route rendered the exact persisted owned messaging contact from native WEB4. The graph showed the signed-in avatar and that contact, and the browser closed the popup. Deep links are 37/48 and inventory is 1607/2277 (657 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_SOCIAL_GRAPH_DIRECT_2026-12-05.md)

## 2026-12-05 — isolated OAPPs popup controls

The shipping OAPPs popup read a persisted WEB5 record in the My, All and Search tabs. The browser submitted search, matched the stored identity in details, closed details, opened the persisted application URL and the public publishing guide, and refreshed the My list. Both Close and Escape dismissed the popup. Browse apps is represented by All OAPPs. The dependency map has its own popup. OAPPs is 13/13 and the inventory is 1606/2277 (656 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_OAPPS_POPUP_CONTROLS_2026-12-05.md)

## 2026-12-05 — isolated NFT provider controls

Native WEB4 returned both persisted owned NFT titles and their distinct Solana and Ethereum providers. The shipping portal filtered to the Ethereum card, opened its exact detail, returned, restored All and refreshed the native catalogue. Escape closed the popup. Refresh was already credited. Escape replaces the generic Dismiss entry. NFT Wallet is 10/64 and the inventory is 1597/2279 (647 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_NFT_PROVIDER_CONTROLS_2026-12-05.md)

## 2026-12-05 — isolated Eggs popup controls

The shipping Eggs popup switched to My Eggs and All Eggs, refreshed against native WEB4, and closed with Escape. Egg and quest information is inline in this popup. Collect egg belongs to discovery outside the popup. The popup row is 10/10 and overall inventory is 1594/2279 (644 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_EGGS_POPUP_CONTROLS_2026-12-05.md)

## 2026-12-05 — isolated generic legacy Games links

Games and Game both opened the normal Games popup. Each loaded the actual isolated WEB5 catalogue, rendered the exact returned count and closed. The distinct Our World link stays with its existing owner. Progress 42/43 for this row and 1591/2282 overall (641 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_GENERIC_LEGACY_GAMES_LINKS_2026-12-05.md)

## 2026-12-05 — isolated Provider activity table completion

Provider activity rendered twelve real WEB4 records. Next and Prev switched between the ten-row and two-row pages. Provider selection and Refresh loaded the expected rows, and Escape closed the browser popup. Provider activity is 9/9 and inventory is 1589/2282 (639 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_PROVIDER_ACTIVITY_TABLE_2026-12-05.md)

## 2026-12-05 — isolated Celestial Map completion and Competition filters

Celestial Map verified space selection, Hide details, refresh, drag, wheel zoom, the public publishing guide and Escape. Competition verified category and season selection against real ranked WEB5 data and closed by Escape. Celestial Map is 12/12, Competition is 11/12, and the inventory is 1584/2284 (634 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_CELESTIAL_AND_COMPETITION_CONTROLS_2026-12-05.md)

## 2026-12-05 — isolated Inventory and Provider Health completion

Inventory opened the public STARNET asset-types guide and closed by Escape after showing persisted WEB4 and WEB5 items. Provider Health ran a scheduled native WEB4 check, stopped polling for the next interval and closed by Escape. Inventory is 11/11 and Provider Health is 6/6. The inventory is 1574/2288 (624 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_INVENTORY_AND_PROVIDER_HEALTH_COMPLETION_2026-12-05.md)

## 2026-12-05 — isolated Activity Feed and Provider activity deep links

The authenticated browser opened Activity Feed and Provider activity directly. Each popup rendered three persisted WEB4 activity records and closed through its normal controls. Progress 36/48 for this row and 1569/2290 overall (619 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_ACTIVITY_FEED_AND_PROVIDER_ACTIVITY_DEEP_LINKS_2026-12-05.md)

## 2026-12-05 — isolated WEB5 direct routes

Three more authenticated direct routes opened their native popups. OApps displayed the saved catalogue item, Competition displayed the saved leaderboard rank, and Celestial Map opened the saved space and body. Deep links are 34/48 and inventory is 1567/2290 (617 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_WEB5_DIRECT_ROUTES_2026-12-05.md)

## 2026-12-05 — isolated grouped World Celestial Map

The grouped World Celestial Map link opened the native WEB5 map and rendered the exact saved celestial space and body. The browser selected the body, matched its persisted details and closed the popup. Progress 54/60 for this row and 1564/2290 overall (614 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_GROUPED_WORLD_CELESTIAL_MAP_2026-12-05.md)

## 2026-12-05 — isolated grouped World Inventory

The grouped World Inventory link opened the saved personal WEB4 item. The native journey also exercised the stored WEB5 catalogue item before reopening the personal list through the grouped menu. Progress 53/60 for this row and 1563/2290 overall (613 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_GROUPED_WORLD_INVENTORY_2026-12-05.md)

## 2026-12-05 — isolated grouped STARNET Quest guide

Publish quests on STARNET opened the exact public CLI guide in a new tab. The browser confirmed the section anchor and closed the tab. Progress 52/60 for this row and 1562/2290 overall (612 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_GROUPED_STARNET_QUEST_GUIDE_2026-12-05.md)

## 2026-12-05 — isolated grouped World OASIS AI

The grouped World OASIS AI link opened the popup, loaded the real WEB6 catalogue and WEB4 subscription data, and displayed the matching model picker. The browser then closed the popup. Progress 51/60 for this row and 1561/2290 overall (611 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_GROUPED_WORLD_OASIS_AI_2026-12-05.md)

## 2026-12-05 — isolated grouped World Competition

The grouped World Competition link opened the popup and showed the exact stored WEB5 rank and tournament state. The browser closed the popup. Progress 50/60 for this row and 1560/2290 overall (610 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_GROUPED_WORLD_COMPETITION_2026-12-05.md)

## 2026-12-05 — isolated grouped Egg Quest navigation

Egg Quests showed the exact persisted quest and its progress. Egg Leaderboard displayed the owned avatar and matching persisted score of 75. The browser closed each destination. Progress 49/60 for this row and 1559/2290 overall (609 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_GROUPED_EGG_QUEST_NAVIGATION_2026-12-05.md)

## 2026-12-05 — isolated grouped WEB5 records navigation

The grouped OApps and Quests submenus opened each My, All and Search view. The browser found the exact owned WEB5 OAPP and Quest in all applicable views. Grouped Network Smart Bricks opened the persisted Holon and displayed its exact stored identity. Progress 47/60 for this row and 1557/2290 overall (607 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_GROUPED_WEB5_RECORDS_NAVIGATION_2026-12-05.md)

## 2026-12-05 — isolated grouped guest sidebar links

At the shipping mobile viewport, the grouped Beam in and Sign up links opened and closed their forms. OPORTAL HOME returned to the signed-out portal root after the native WEB4 revocation. Progress 38/60 for this row and 1548/2290 overall (598 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_GROUPED_GUEST_SIDEBAR_LINKS_2026-12-05.md)

## 2026-12-05 — isolated Files Clans and Settings deep links

Direct navigation to Files and Clans loaded their native WEB4 lists. Settings opened Preferences and loaded the real routing settings. All three popups closed through the normal browser controls. Progress 31/48 for this row and 1545/2290 overall (595 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_FILES_CLANS_AND_SETTINGS_DEEP_LINKS_2026-12-05.md)

## 2026-12-05 — isolated grouped Platform links

The browser expanded the grouped OASIS Platform submenu and followed Overview, Documentation, Architecture and Flightmap to their exact public documents and section anchors. Each new tab opened without an opener. Progress 35/60 for this row and 1542/2290 overall (592 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_GROUPED_PLATFORM_LINKS_2026-12-05.md)

## 2026-12-05 — isolated legacy Platform links

The browser expanded OASIS Platform in the legacy menu. Overview, Documentation, Architecture and Flightmap each opened the exact public destination. The browser followed the canonical OASIS redirect and confirmed the Architecture and Flightmap anchors. Progress 40/43 for this row and 1537/2290 overall (587 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_LEGACY_PLATFORM_LINKS_2026-12-05.md)

## 2026-12-05 — isolated grouped Wizard Network navigation

The grouped Network submenu opened HyperDrive, Provider activity and ONODE under the isolated Wizard session. The browser loaded real WEB4 routing state, activity records and node discovery and closed each popup. Progress 30/60 for this row and 1532/2290 overall (582 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_GROUPED_WIZARD_NETWORK_NAVIGATION_2026-12-05.md)

## 2026-12-05 — isolated legacy guest sidebar links

At the shipping mobile viewport, Beam in and Sign up opened the corresponding guest forms and closed. OPORTAL HOME navigated to the portal root and displayed the guest header after native WEB4 sign-out. Progress 35/43 for this row and 1528/2290 overall (578 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_LEGACY_GUEST_SIDEBAR_LINKS_2026-12-05.md)

## 2026-12-05 — isolated grouped Eggs links

The browser expanded the grouped Eggs submenu and opened My Eggs and All Eggs. Both views displayed the same owned egg saved through the native WEB4 discovery API and closed successfully. Progress 26/60 for this row and 1525/2290 overall (575 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_GROUPED_EGGS_LINKS_2026-12-05.md)

## 2026-12-05 — isolated grouped Missions links

The grouped All Missions and Search Missions links opened the intended tabs. The browser loaded the exact saved WEB5 Mission in both views and closed each popup. Progress 23/60 for this row and 1522/2290 overall (572 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_GROUPED_MISSIONS_LINKS_2026-12-05.md)

## 2026-12-05 — isolated legacy sidebar Inventory and WEB5 destinations

Seven legacy links opened native populated surfaces. World opened Inventory, OApps, Quests, Missions, Celestial Map and Competition. Network opened Smart Bricks and showed the exact saved Holon. The legacy sidebar is 32/43 and inventory is 1520/2290 (570 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_LEGACY_WEB5_NAVIGATION_2026-12-05.md)

## 2026-12-05 — isolated grouped sidebar Account navigation

The shipping grouped drawer opened Account and all eleven authenticated destinations. My Avatar, Wallet, NFT Wallet, Karma, Messages & Chat, Search Avatars, Gifts, Clans, My Files, Subscription and Settings completed real WEB4 reads. Search returned the exact owned avatar and Subscription showed the persisted Free plan. Progress 21/60 for this row and 1513/2290 overall (563 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_GROUPED_SIDEBAR_ACCOUNT_NAVIGATION_2026-12-05.md)

## 2026-12-05 — isolated legacy World OASIS AI

The OASIS AI link opened the AI popup from the legacy World submenu. The browser completed the native WEB6 model catalogue and WEB4 subscription reads, rendered the model picker and closed the popup. Progress 25/43 for this row and 1500/2290 overall (550 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_LEGACY_WORLD_OASIS_AI_2026-12-05.md)

## 2026-12-05 — isolated Eggs navigation from Dashboard and legacy World

The browser opened Eggs from the Dashboard and from the legacy World submenu, read the same egg persisted through native WEB4 discovery and closed each popup. Dashboard is 32/32 and the legacy sidebar is 24/43. Inventory is 1499/2290 (549 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_EGGS_NAVIGATION_2026-12-05.md)

## 2026-12-05 — isolated Dashboard OAPPs shortcut

The Dashboard OAPPs shortcut opened My OAPPs and loaded the exact stored WEB5 catalogue identity and name. The browser then closed the popup. Progress 31/32 for this row and 1496/2290 overall (546 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_DASHBOARD_OAPPS_SHORTCUT_2026-12-05.md)

## 2026-12-05 — isolated Dashboard competition rank card

My Rank This Year opened Competition from the shipping Dashboard. The browser displayed the owned WEB5 rank and registered tournament and read the exact persisted registration back from the API. Progress 30/32 for this row and 1495/2290 overall (545 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_DASHBOARD_COMPETITION_RANK_CARD_2026-12-05.md)

## 2026-12-05 — Quest popup location inventory reconciliation

Quest details display the linked Geo hotspot ID and Handoff URI as text. The Map popup owns quest-location navigation and has its own inventory entries. Removing the earlier Quest popup annotation makes Quests 13/13 and the inventory 1494/2290 (544 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_QUEST_LOCATION_INVENTORY_RECONCILIATION_2026-12-05.md)

## 2026-12-05 — isolated Dashboard OASIS AI shortcut

The Dashboard OASIS AI shortcut reopened the shipping AI popup, completed real WEB6 model catalogue and WEB4 subscription reads, rendered the resulting model picker and closed. Progress 29/32 for this row and 1494/2291 overall (544 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_DASHBOARD_OASIS_AI_SHORTCUT_2026-12-05.md)

## 2026-12-05 — isolated legacy sidebar Network navigation

The Wizard account expanded the legacy Network submenu and opened HyperDrive, Provider activity and ONODE. The browser loaded the WEB4 routing state, activity list and ONODE discovery response and closed each popup. Progress 22/43 for this row and 1493/2291 overall (543 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_LEGACY_SIDEBAR_NETWORK_NAVIGATION_2026-12-05.md)

## 2026-12-05 — isolated Dashboard Wizard network shortcuts

The ONET and ONODE Dashboard shortcuts opened and closed under the isolated Wizard account required by these WEB4 routes. The browser checked the ONET network state and matched the ONODE selector to the API node list. Progress 28/32 for this row and 1489/2291 overall (539 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_DASHBOARD_WIZARD_NETWORK_SHORTCUTS_2026-12-05.md)

## 2026-12-05 — isolated Avatar portrait

The browser selected a PNG through the shipping Avatar popup file chooser, received a native WEB4 save acknowledgement, independently read the exact stored bytes, then reloaded and rendered the image from the API. Avatar is 15/15. The previous Edit profile label described the already counted fields, Save Changes and Discard. Inventory is 1487/2291 (537 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_AVATAR_PORTRAIT_2026-12-05.md)

## 2026-12-05 — isolated Dashboard configuration shortcuts

Settings opened Preferences and loaded native routing settings. HyperDrive opened the overview and completed native status and metrics reads. Clans opened the real WEB4 directory. The browser closed each surface. Progress 26/32 for this row and 1484/2292 overall (534 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_DASHBOARD_CONFIGURATION_SHORTCUTS_2026-12-05.md)

## 2026-12-05 — isolated Dashboard Map entries

View Map and the Map shortcut both opened the Map popup. The browser compared the displayed visit and location counters with the native WEB4 response before closing each popup. Progress 23/32 for this row and 1481/2292 overall (531 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_DASHBOARD_MAP_ENTRIES_2026-12-05.md)

## 2026-12-05 — isolated Global Search directory filters

Celestial Bodies and All each returned the exact owned and persisted WEB5 identity in the shipping Global Search popup. Both closed successfully. The Zomes filter remains open. Progress 14/15 for this row and 1479/2292 overall (529 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_GLOBAL_SEARCH_DIRECTORY_FILTERS_2026-12-05.md)

## 2026-12-05 — isolated Avatar profile popup

The Dashboard profile opened the authenticated Avatar popup. The browser discarded edits without sending a write, then saved all six fields and independently reopened the profile to read back the exact values and new native revisions. It closed by button and by Escape. Progress 12/16 for this row and 1477/2292 overall (527 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_AVATAR_PROFILE_POPUP_2026-12-05.md)

## 2026-12-05 — isolated Missions Escape

The browser reopened Missions from the Dashboard card, verified the previously saved native WEB5 mission, pressed Escape and returned to the portal home. Progress 13/13 for this row and 1471/2292 overall (521 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_MISSIONS_ESCAPE_2026-12-05.md)

## 2026-12-05 — isolated Karma popup controls

The native Karma popup rendered the authenticated score, statistics and exact weighting values. Load more displayed the persisted older record, and refresh returned to the newest page with the newly saved record. The browser then dismissed the popup with Escape. Progress 9/9 for this row and 1470/2292 overall (520 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_KARMA_POPUP_CONTROLS_2026-12-05.md)

## 2026-12-05 — isolated Quest controls and Dashboard Quests card

The Dashboard Quests card opened a persisted WEB5 Quest. The browser used My Quests, All Quests, Search, Refresh, the search input and submit, exact saved details, and Escape after reopening. Quest controls are 13/14 and Dashboard is 21/32. The inventory is 1465/2292 (515 isolated and 950 hosted). The previous Back to results label referred to the Close details button. [Evidence](Evidence/OPORTAL_ISOLATED_QUEST_CONTROLS_2026-12-05.md)

## 2026-12-05 — isolated account deep links

Five direct URLs opened the corresponding shipping portal popups and rendered native WEB4 data. The browser verified closure and the fixture cleanup passed. Progress 28/48 for this row and 1457/2293 overall (507 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_ACCOUNT_DEEP_LINKS_2026-12-05.md)

## 2026-12-05 — isolated legacy sidebar Account navigation

The shipping portal opened the legacy sidebar and its Account submenu. My Avatar, Wallet, NFT Wallet, Karma, Messages & Chat, Search Avatars, Gifts, Clans, My Files, Subscription and Settings then opened their native destinations and loaded real WEB4 data. Avatar search found the owned fixture and Subscription displayed the persisted Free plan. The browser receipt recorded successful closure and fixture cleanup. Legacy sidebar is 18/43 and inventory is 1452/2293 (502 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_OLD_SIDEBAR_ACCOUNT_2026-12-05.md)

## 2026-12-05 — isolated Dashboard NFT and GeoNFT cards

Both cards opened the corresponding NFT tab, completed its native WEB4 read, and closed. Dashboard is 20/32 and inventory is 1439/2293 (489 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_DASHBOARD_NFT_CARDS_2026-12-05.md).

## 2026-12-05 — isolated Karma Ledger Escape

The browser reopened the authenticated Karma Ledger, displayed the newly persisted WEB4 activity record, then pressed Escape and landed back at the portal home. Karma Ledger is 6/6 and the inventory is 1437/2293 (487 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_KARMA_LEDGER_ESCAPE_2026-12-05.md).

## 2026-12-05 — isolated Login and Settings authenticator

Login is 17/17 and Settings is 22/46. Native WEB4 confirmed a fresh sign-in challenge and the full authenticator setup, replacement and disable cycle. Inventory is 1436/2293 (486 isolated and 950 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_MFA_RESTART_AND_SETTINGS_2026-12-05.md).

## 2026-12-05 — isolated Missions and Subscription Dashboard cards

The Missions card opened the exact saved WEB5 record. The browser verified the three tabs, refresh, search input and submit. Subscription showed the exact owned Free plan from WEB4. Missions is 12/13, Dashboard is 18/32 and inventory is 1427/2293 (477 isolated, 950 hosted). [Browser evidence](Evidence/OPORTAL_ISOLATED_MISSIONS_AND_SUBSCRIPTION_CARDS_2026-12-05.md).

## 2026-12-05 — isolated Settings Security controls

Accepted native browser runs verified the Security tab, sealing and retention inputs, and the read-only account deletion review. Settings is 14/46 and inventory is 1419/2294 (469 isolated, 950 hosted). [Browser evidence](Evidence/OPORTAL_ISOLATED_SETTINGS_SECURITY_CONTROLS_2026-12-05.md).

## 2026-12-05 — isolated Clan and Avatar Search complete

The Clan browser matched the saved record through Browse, Clan Detail and both Refresh controls, then dismissed with Escape. The Avatar Search browser returned the exact owned directory result and dismissed with Close and Escape. Clan is 17/17, Avatar Search is 7/7 and inventory is 1415/2294 (465 isolated, 950 hosted). [Browser evidence](Evidence/OPORTAL_ISOLATED_CLAN_AVATAR_SEARCH_COMPLETE_2026-12-05.md).

## 2026-12-05 — isolated Wallet Networks and Transfer form

The shipping browser created an unfunded wallet, read back its native default flag and exact public address, and verified the three Wallet tabs, three Transfer inputs, source selector and Escape. Wallet is 15/23 and inventory is 1409/2294 (459 isolated, 950 hosted). [Browser evidence](Evidence/OPORTAL_ISOLATED_WALLET_TABS_AND_TRANSFER_FORM_2026-12-05.md).

## 2026-12-05 — isolated Subscription Admin invoice controls

The accepted Wizard browser entered Invoices, retried the interrupted read and showed the native WEB4 invoice table. Subscription Admin is 23/60 and inventory is 1401/2294 (451 isolated, 950 hosted). [Browser evidence](Evidence/OPORTAL_ISOLATED_ADMIN_INVOICE_CONTROLS_2026-12-05.md).

## 2026-12-05 — isolated Dashboard, Clan and Live Chat controls

The prior accepted browser run verified the Dashboard Messages and Search entries, three Clan create controls and three Live Chat controls through native WEB4 persistence. Dashboard is 16/32, Clan is 12/17, Messaging is 17/27 and inventory is 1398/2294 (448 isolated, 950 hosted). [Browser evidence](Evidence/OPORTAL_ISOLATED_CLAN_CHAT_DIRECTORY_CONTROLS_2026-12-05.md).

## 2026-12-05 — isolated Map route form controls

The accepted native route run selected Walks & Routes, supplied a GPX file, changed the saved title and pasted the owned route ID to read it back. Map is 33/65 and inventory is 1390/2294 (440 isolated, 950 hosted). [Browser evidence](Evidence/OPORTAL_ISOLATED_MAP_ROUTE_INPUTS_2026-12-05.md).

## 2026-12-05 — isolated Map inputs and Dashboard map entry

The accepted real renderer run used the Dashboard View Map control, set the search location and radius, refreshed, selected the owned map item and applied the zoom and pan inputs. Map is 29/65, Dashboard is 14/32 and inventory is 1386/2294 (436 isolated, 950 hosted). [Browser evidence](Evidence/OPORTAL_ISOLATED_MAP_CONTROL_INPUTS_2026-12-05.md).

## 2026-12-05 — isolated Avatar Search query and submit

The accepted native browser filled the directory query, clicked Search and rendered the exact owned WEB4 avatar. Avatar Search is 6/7 and inventory is 1377/2294 (427 isolated, 950 hosted). [Browser evidence](Evidence/OPORTAL_ISOLATED_AVATAR_SEARCH_CONTROLS_2026-12-05.md).

## 2026-12-05 — isolated Subscription Admin form controls

Previously accepted native WEB4 browser runs exercised the plan grant tab and inputs, app account fields, and one-time key display. The same grant and app account mutations were read back on owned data. Subscription Admin is 20/60 and inventory is 1375/2295 (425 isolated, 950 hosted). [Browser evidence](Evidence/OPORTAL_ISOLATED_ADMIN_FORM_CONTROLS_2026-12-05.md).

## 2026-12-05 — isolated Wallet default selection

The accepted native Wallet run cleared the default checkbox and read back the same saved address with its default flag false. The duplicate Create wallet label now points to the single Create Solana Wallet button. Wallet is 7/23 and inventory is 1363/2295 (413 isolated, 950 hosted). [Browser evidence](Evidence/OPORTAL_ISOLATED_WALLET_DEFAULT_2026-12-05.md).

## 2026-12-05 — isolated grouped Missions navigation

The accepted grouped sidebar opened World, expanded Missions and used My Missions to render the exact persisted WEB5 record. The grouped sidebar is 8/60 and inventory is 1362/2296 (412 isolated, 950 hosted). [Browser evidence](Evidence/OPORTAL_ISOLATED_GROUPED_MISSIONS_MENU_2026-12-05.md).

## 2026-12-05 — isolated Global Search Escape dismissal

The accepted keyboard verifier pressed Escape after reading the owned WEB4 directory result and observed the modal close. Global Search is 12/15 and inventory is 1359/2296 (409 isolated, 950 hosted). [Browser evidence](Evidence/OPORTAL_ISOLATED_GLOBAL_SEARCH_ESCAPE_2026-12-05.md).

## 2026-12-05 — isolated WEB5 Global Search

Holons and Quests displayed the exact owned WEB5 records. The OAPP action opened the specific published identity in the launcher. Global Search is 11/15 and inventory is 1358/2296 (408 isolated, 950 hosted). [Browser evidence](Evidence/OPORTAL_ISOLATED_GLOBAL_SEARCH_WEB5_2026-12-05.md).

## 2026-12-05 — isolated Gifts complete

The shipping browser loaded My Gifts directly, sent a holon reference, read it back from the recipient account, paged through older history and dismissed the popup with Escape. Gifts is 14/14 and inventory is 1355/2296 (405 isolated, 950 hosted). [Browser evidence](Evidence/OPORTAL_ISOLATED_GIFTS_COMPLETE_2026-12-05.md).

## 2026-12-05 — isolated Login MFA input and recovery choice

Previously accepted WEB4 CI verified entering the authenticator code and selecting recovery mode through the shipping form. Both input controls now have distinct inventory receipts. Login is 16/17 and inventory is 1351/2296 (401 isolated, 950 hosted). [Browser evidence](Evidence/OPORTAL_ISOLATED_MFA_INPUTS_2026-12-05.md).

## 2026-12-05 — isolated Login Escape dismissal

Escape dismissed the signed-out `/beamin` form without submitting an authentication request. Login is 14/17 and inventory is 1349/2296 (399 isolated, 950 hosted). [Browser evidence](Evidence/OPORTAL_ISOLATED_LOGIN_ESCAPE_2026-12-05.md).

## 2026-12-05 — isolated Global Search OAPP filter

The accepted browser run selected the OAPPs filter and displayed the exact stored WEB5 result. Global Search is 8/15 and inventory is 1348/2296 (398 isolated, 950 hosted). [Browser evidence](Evidence/OPORTAL_ISOLATED_GLOBAL_SEARCH_OAPP_FILTER_2026-12-05.md).

## 2026-12-05 — isolated Login keyboard submission

Pressing Enter in the shipping password field authenticated the owned avatar and read back the matching WEB4 profile. Login is 13/17 and inventory is 1347/2296 (397 isolated, 950 hosted). [Browser evidence](Evidence/OPORTAL_ISOLATED_LOGIN_ENTER_2026-12-05.md).

## 2026-12-05 — hosted standalone password visibility

Four independent visibility buttons passed in Edge, and the inventory now lists each one. Standalone Reset is 9/9, Activate is 5/9, and total inventory is 1346/2296 (396 isolated, 950 hosted). [Browser evidence](Evidence/OPORTAL_HOSTED_STANDALONE_PASSWORD_VISIBILITY_2026-12-05.md).

## 2026-12-05 — hosted modal backdrop dismissal

OPORTAL dev 0998c45 clears the selected modal block on backdrop dismissal. Hosted Edge passed, bringing shared controls to 5/11 and inventory to 1342/2294 (396 isolated, 946 hosted). [Browser evidence](Evidence/OPORTAL_HOSTED_BACKDROP_DISMISSAL_2026-12-05.md).

## 2026-12-05 — isolated Wallet Refresh and Copy Address

The Wallet popup matched its native refreshed record and copied its exact public address. Wallet is 6/24 and inventory is 1341/2294 (396 isolated, 945 hosted). [Browser evidence](Evidence/OPORTAL_ISOLATED_WALLET_REFRESH_COPY_2026-12-05.md).

## 2026-12-05 — isolated Remember me and credential inputs

Both storage modes passed isolated WEB4 CI with exact native profile readback. Login is 12/17 and inventory is 1339/2294 (394 isolated, 945 hosted). [Browser evidence](Evidence/OPORTAL_ISOLATED_REMEMBER_ME_2026-12-05.md).

## 2026-12-05 — isolated Signup fields

All six remaining fields passed native WEB4 browser registration and same-avatar sign-in. Signup is 13/13 and inventory is 1336/2294 (391 isolated, 945 hosted). [Browser evidence](Evidence/OPORTAL_ISOLATED_SIGNUP_FIELDS_2026-12-05.md).

## 2026-12-05 — isolated AI and Gifts direct routes

Two accepted native browser journeys independently proved their authenticated direct entry routes. Deep links are 23/48 and inventory is 1330/2294 (385 isolated, 945 hosted). [Route evidence](Evidence/OPORTAL_ISOLATED_AI_GIFTS_DIRECT_ROUTES_2026-12-05.md).

## 2026-12-05 — hosted Signup navigation and dismissal

Beam In, Close and Escape passed in Edge. Signup is 7/13 and inventory is 1328/2294 (383 isolated, 945 hosted). [Browser evidence](Evidence/OPORTAL_HOSTED_SIGNUP_NAVIGATION_2026-12-05.md).

## 2026-12-05 — hosted recovery navigation and dismissal

Back to login, Close and Escape passed in Edge. Forgot Password is 6/6 and the inventory is 1325/2294 (383 isolated, 942 hosted). [Browser evidence](Evidence/OPORTAL_HOSTED_FORGOT_CONTROLS_2026-12-05.md).

## 2026-12-05 — isolated Global Search Enter

Five popup controls passed real WEB4 browser CI. Global Search is 7/15 and inventory is 1322/2294 (383 isolated, 939 hosted). [Browser evidence](Evidence/OPORTAL_ISOLATED_GLOBAL_SEARCH_ENTER_2026-12-05.md).

## 2026-12-05 — hosted WEB6 Orchestrator routes deployed

Dev OpenAPI now exposes both Orchestrator methods. The signed-out list returns 401. Authenticated hosted verification remains open. [Deployment evidence](Evidence/OPORTAL_HOSTED_WEB6_ORCHESTRATOR_ROUTE_2026-12-05.md).

## 2026-12-05 — hosted login form controls

The dev alias passed password visibility and sign-in form switching in Edge. Login is 9/17. Inventory is 1317/2294 (378 isolated, 939 hosted). [Browser evidence](Evidence/OPORTAL_HOSTED_LOGIN_FORM_CONTROLS_2026-12-05.md).

## 2026-12-05 — isolated Data, Avatar and NFT controls

Four passing WEB4 browser receipts bring Data to 42/42, standalone Avatar to 11/11 and NFT Wallet to 7/64. Inventory is 1315/2294 (378 isolated, 937 hosted). [Browser evidence](Evidence/OPORTAL_ISOLATED_DATA_AVATAR_NFT_CONTROLS_2026-12-05.md).

## 2026-12-05 — isolated linked Data record and hosted presentations

The shipping Data popup opened the exact stored child verified by WEB4 and an independent Mongo read. Hosted Edge also verified three presentation viewer links. Inventory is 1308/2294 (371 isolated, 937 hosted). [Data evidence](Evidence/OPORTAL_ISOLATED_DATA_LINKED_RECORD_2026-12-05.md) · [Browser evidence](Evidence/OPORTAL_HOSTED_PRESENTATION_LINKS_2026-12-05.md).

## 2026-12-05 — hosted WEB6 Orchestrator deployment readback

The dev service responded to health and OpenAPI checks. Its generated schema did not yet expose the Orchestrator routes after the Development pin landed. Hosted acceptance remains open. [Readback](Evidence/OPORTAL_HOSTED_WEB6_ORCHESTRATOR_ROUTE_2026-12-05.md).

## 2026-12-05 — hosted Developer Portal product and SDK repositories

Mike (GPT) verified 16/17 public repository controls in Edge. The STARNET GitHub link returned 404 and has an owner action. Overall inventory is 1304/2294 (370 isolated, 934 hosted). [Browser evidence](Evidence/OPORTAL_HOSTED_PUBLIC_REPOSITORY_LINKS_2026-12-05.md).

## 2026-12-05 — hosted Developer Portal GitHub documentation

Mike (GPT) verified 49/49 public documentation clicks, covering 47 distinct inventory controls. Developer Portal is 759/1066 and overall inventory is 1288/2294 (370 isolated, 918 hosted). [Browser evidence](Evidence/OPORTAL_HOSTED_GITHUB_DOCUMENTATION_2026-12-05.md).

## 2026-12-05 — isolated standalone Avatar profile

Mike (GPT) verified the standalone profile load, edit, cancel, save and return against WEB4, including fresh readback of three saved fields. Avatar is 8/11 and the inventory is 1241/2294 (370 isolated, 871 hosted). [Browser evidence](Evidence/OPORTAL_ISOLATED_STANDALONE_AVATAR_2026-12-05.md).

## 2026-12-05 — Data detail action inventory

The shipping Data detail pane exposes separate JSON and original-file downloads, and an image preview for a stored image. The inventory now names the distinct file download and preview, and distinguishes Escape dismissal from the close button. Data is 38/42 and the inventory is 1233/2294. File and linked-record qualifications are pending.

## 2026-12-05 — isolated WEB4 Data and WEB6 Orchestrator

Mike (GPT) accepted three isolated browser receipts. Data reached 38/41 and AI reached 20/39. Inventory is 1233/2293 (362 isolated, 871 hosted). [Data evidence](Evidence/OPORTAL_ISOLATED_DATA_PROVIDER_OFFCHAIN_2026-12-05.md) · [Orchestrator evidence](Evidence/OPORTAL_ISOLATED_WEB6_ORCHESTRATOR_2026-12-05.md).

## 2026-12-05 — hosted public documentation and API package links

Mike (GPT) verified 8/8 browser clicks covering seven labeled controls. Inventory is 1216/2293 (345 isolated, 871 hosted). [Browser evidence](Evidence/OPORTAL_HOSTED_DOCS_PACKAGE_MCP_LINKS_2026-12-05.md).

## 2026-12-05 — hosted Developer Portal ecosystem destinations

Mike (GPT) verified 37/40 labeled destination controls in Edge. The three failed destinations are under existing DNS owner actions. The inventory is 1209/2293 (345 isolated, 864 hosted). [Browser evidence](Evidence/OPORTAL_HOSTED_ECOSYSTEM_DESTINATIONS_2026-12-05.md).

## 2026-12-05 — hosted Developer Portal Learn destinations

Mike (GPT) verified 13/13 visible Learn destination controls in Edge. The inventory is 1172/2293 (345 isolated, 827 hosted). [Browser evidence](Evidence/OPORTAL_HOSTED_LEARN_LINKS_2026-12-05.md).

## 2026-12-05 — hosted touch navigation

The shared mobile drawer opened and closed in a hosted Edge touch viewport. Inventory is 1159/2293 (345 isolated, 814 hosted). [Browser evidence](Evidence/OPORTAL_HOSTED_TOUCH_NAVIGATION_2026-12-05.md).

## 2026-12-05 — isolated Settings Preferences

Eight verified controls bring Settings to 10/46 and the inventory to 1158/2293 (345 isolated, 813 hosted). Four browser preferences survived a reload. Both linked destinations read real WEB4 data. [Browser evidence](Evidence/OPORTAL_ISOLATED_SETTINGS_PREFERENCES_2026-12-05.md).

## 2026-12-05 — hosted NFT, OApp, Providers, Seeds and Common UI source matrix

Mike (GPT) verified 236/236 visible source links in Edge, covering 214 distinct additional destinations. Inventory is 1150/2293 (337 isolated, 813 hosted). [Browser evidence](Evidence/OPORTAL_HOSTED_NFT_OAPP_PROVIDERS_SEEDS_COMPONENT_MATRIX_2026-12-05.md).

## 2026-12-05 — Developer Portal cache-key readback

The cache-keyed fragment on the dev alias matches the committed shipping bytes. [Hosted evidence](Evidence/OPORTAL_HOSTED_DEVELOPER_CACHE_KEY_2026-12-05.md).

## 2026-12-05 — isolated Data search fields

Both Data search controls passed isolated WEB4 CI with exact owned results. Data is 27/41 and the inventory is 936/2293 (337 isolated, 599 hosted). [Browser evidence](Evidence/OPORTAL_ISOLATED_DATA_SEARCH_FIELDS_2026-12-05.md).

## 2026-12-05 — isolated header, inline reset and Messaging Notifications

Mike (GPT) reconciled five passing browser receipts against real isolated WEB4. Header is 16/16, inline reset 8/8 and Messaging 14/27. Inventory is 934/2293 (335 isolated, 599 hosted). [Browser evidence](Evidence/OPORTAL_ISOLATED_HEADER_RESET_MESSAGING_2026-12-05.md).

## 2026-12-05 — hosted Karma, Map, Messages and Mission source matrix

Mike (GPT) verified 137/137 visible source links in hosted Edge, covering 117 distinct destinations. Inventory is 914/2293 (315 isolated, 599 hosted). [Browser evidence](Evidence/OPORTAL_HOSTED_KARMA_MAP_MESSAGES_MISSION_COMPONENT_MATRIX_2026-12-05.md).

## 2026-12-05 — hosted Eggs, Game and Quest source matrix

Mike (GPT) verified 54/54 visible source links in hosted Edge, covering 48 distinct destinations. Inventory is 797/2293 (315 isolated, 482 hosted). [Browser evidence](Evidence/OPORTAL_HOSTED_EGGS_GAME_QUEST_COMPONENT_MATRIX_2026-12-05.md).

## 2026-12-05 — hosted Data Screen source matrix

Mike (GPT) verified 94/94 visible Data Screen source links in Edge, covering 79 distinct public destinations. Overall inventory is 749/2293 (315 isolated, 434 hosted). [Browser evidence](Evidence/OPORTAL_HOSTED_DATA_COMPONENT_MATRIX_2026-12-05.md).

## 2026-12-05 — Off-Chain inventory and CI outcome registration

Mike (GPT) added the separate Off-Chain name and description inputs after inspecting the shipping form. Data is 25/41 and the inventory is 670/2293. The isolated run is pending. The CI receipt reader now recognizes the six new named browser scenarios and their replacements are recorded in claims.

## 2026-12-05 — isolated Gifts send, receive, open and history

Mike (GPT) accepted nine new Gifts controls after real isolated WEB4 browser CI confirmed the stored send, receive, open and history sequence. Gifts is 10/14 and the inventory is 670/2291 (315 isolated, 355 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_GIFTS_2026-12-05.md).

## 2026-12-05 — hosted Avatar matrix and isolated WEB5 dashboard entries

Mike (GPT) verified 56 Avatar source links representing 43 distinct destinations in hosted Edge and reconciled the dashboard Games and Browse OAPPs controls with the accepted WEB5 browser run. Inventory is 661/2291 (306 isolated, 355 hosted). [Avatar matrix](Evidence/OPORTAL_HOSTED_AVATAR_COMPONENT_MATRIX_2026-12-05.md) · [Dashboard entries](Evidence/OPORTAL_ISOLATED_DASHBOARD_2026-12-05.md).

## 2026-12-05 — hosted Auth and Identity source matrix

Mike (GPT) verified 48 visible source links for 47 distinct public destinations in Edge. Inventory is 616/2291 (304 isolated, 312 hosted). [Browser evidence](Evidence/OPORTAL_HOSTED_AUTH_COMPONENT_MATRIX_2026-12-05.md).

## 2026-12-05 — isolated Files controls

Mike (GPT) accepted the four remaining Files controls from real isolated WEB4 browser CI. Files is 14/14 and the inventory is 569/2291 (304 isolated, 265 hosted). [Evidence](Evidence/OPORTAL_ISOLATED_FILES_CONTROLS_2026-12-05.md).

## 2026-12-05 — Developer Portal inventory based on visible links

Mike (GPT) compared the visible matrix to the hidden legacy source list in hosted Edge. Removed 130 entries that existed only in hidden markup, with no prior receipt credits for those destinations. Developer Portal is 107/1066, and the overall inventory is 565/2291. [Audit evidence](Evidence/OPORTAL_DEVELOPER_MATRIX_INVENTORY_AUDIT_2026-12-05.md).

## 2026-12-05 — isolated dashboard entries and hosted source matrix

Mike (GPT) verified 41 live matrix links covering 36 distinct public source destinations. The isolated dashboard CI adds six entry controls, bringing the dashboard to 11/32. Inventory is 565/2421 (300 isolated, 265 hosted). [Hosted matrix](Evidence/OPORTAL_HOSTED_COMMON_COMPONENT_MATRIX_2026-12-05.md) and [isolated dashboard](Evidence/OPORTAL_ISOLATED_DASHBOARD_2026-12-05.md).

## 2026-12-05 — hosted Developer Portal companion cards

Mike (GPT) verified six of eight cards in hosted Edge. The React site did not resolve, and the OPORTAL-JS repository returned 404 to a signed-out browser. Both are tracked in the existing owner actions. Inventory is 523/2421 (294 isolated, 229 hosted). [Browser evidence](Evidence/OPORTAL_HOSTED_COMPANION_CARDS_2026-12-05.md).

## 2026-12-05 — hosted Developer Portal component repositories

Mike (GPT) clicked the six SDK repository cards in hosted Edge. Each exact public repository opened in a separate tab with HTTP 200, the expected repository title and no opener. Inventory is 517/2421 (294 isolated, 223 hosted). [Browser evidence](Evidence/OPORTAL_HOSTED_COMPONENT_REPOSITORIES_2026-12-05.md).

## 2026-12-05 — isolated Data control receipt reconciliation

Mike (GPT) matched 15 Data controls to actions in accepted isolated WEB4 browser runs. The Data popup is 25/39 and the inventory is 511/2421 (294 isolated, 217 hosted). [Control receipts](Evidence/OPORTAL_INVENTORY_RECEIPTS_2026-12-04.md).

## 2026-12-05 — hosted Menu Message

Mike (GPT) verified the visible Menu Message after clicking the header notification bell while its actual hosted fragment was loading. This adds one hosted inventory action. Inventory is 496/2421 (279 isolated, 217 hosted). [Browser evidence](Evidence/OPORTAL_HOSTED_MENU_MESSAGE_2026-12-05.md).

## 2026-12-05 — hosted Avatar reset alias

Mike (GPT) verified that both hosted Avatar reset URL forms retain the query and render the standalone password reset form. One distinct inventory action is credited, bringing the inventory to 495/2421 (279 isolated, 216 hosted). [Browser evidence](Evidence/OPORTAL_HOSTED_AVATAR_RESET_ALIAS_2026-12-05.md).

## 2026-12-05 — isolated Notifications and hosted sign-in links

Mike (GPT) accepted four new isolated browser checks from the Notifications run. The Notifications panel is 9/9 and the shared header is 8/16. Hosted Edge also confirmed the existing Beam In and Sign Up credits on the fixed build. The inventory is 494/2421 (279 isolated, 215 hosted). [Browser evidence](Evidence/OPORTAL_ISOLATED_NOTIFICATIONS_2026-12-05.md).

## 2026-12-05 — hosted guest portal header

Mike (GPT) verified seven shared header controls in hosted Edge. The header row is 7/16 and the inventory is 490/2421 (275 isolated, 215 hosted). [Browser evidence](Evidence/OPORTAL_HOSTED_HEADER_2026-12-05.md).

## 2026-12-05 — hosted standalone training pages

Mike (GPT) reconciled two hosted standalone page loads with the archived Edge resource receipt. Both pages served their tracked bytes and reached the expected PDF. A separate hosted Edge run clicked both fallback anchors with automatic refresh disabled by the browser sandbox. Both returned PDF responses. Inventory is 483/2421 (275 isolated, 208 hosted).

## 2026-12-05 — isolated Karma Ledger and Inventory

**479/2421** verified. Both real browser runs passed. Karma Ledger filtered, paged and refreshed stored WEB4 records. Personal Inventory and the STARNET catalogue showed owned WEB4 and WEB5 records, including filter, details and refresh. Both direct links and close behavior passed. The repeated Return to inventory entry described the same control as Close details. Release checklist **19/24**. [Receipt](Evidence/OPORTAL_ISOLATED_KARMA_INVENTORY_2026-12-05.md)


## 2026-12-05 — Files upload inputs and delete confirmation

**469/2422** verified. The retained isolated WEB4 case chose the Upload tab, selected an owned file, entered its description, verified the stored binary round trip, and accepted the delete confirmation. The Files markup and handler are byte-identical at the tested and current portal revisions. Four controls now count. Upload File and Upload selected file referred to the same button, so the inventory keeps the displayed label. Release checklist **19/24**. [Isolated CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46536536006)


## 2026-12-05 — isolated Avatar input and dashboard entry evidence

**465/2423** verified. The accepted WEB4 browser case clicked the dashboard's Edit avatar control, entered first name and address, saved the profile and independently read back both fields with matching persisted revisions. The dashboard control and form markup are unchanged. The current handler adds a save-admission error message and updates portrait behavior. Save Changes and Save profile denoted the same button, so the duplicate was removed. Release checklist **19/24**. [Isolated CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/45210041080)


## 2026-12-04 — dashboard controls and isolated WEB4 evidence

**462/2424** verified. The accepted isolated WEB4 browser run signed in to the dashboard and clicked the Files, Wallets, and Karma cards. Each opened its real popup and rendered the WEB4 response. The dashboard fragment and those popup handlers are identical at the qualified and current portal commits. The inventory now names the 32 actual dashboard controls, including cards whose icons repeat. It removes generic duplicates that had no separate control. The additional WEB4 navigation case is staged in 10f7df3d41. Release checklist **19/24**. [CI receipt](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47473860096)


## 2026-12-04 — Developer Portal GraphQL entry links

**458/2426** verified. The hosted WEB4 GraphQL link opened the Nitro IDE, whose shell and controls rendered in Edge. STARNET and WEB6–WEB10 returned HTTP 401 to signed-out browsers. No GraphQL operations were sent. Release checklist **19/24**. [Receipt](Evidence/OPORTAL_HOSTED_DEVELOPER_GRAPHQL_2026-12-04.md)


## 2026-12-04 — Developer Portal API entry links

**457/2426** verified. Hosted Edge opened all 14 Developer Portal API entry links and rendered the real OpenAPI references. Live and development WEB6 instead opened the public agent demo. Portal dev commit 994dd0c points both links directly at Swagger. The changed source opened both live reference documents in Edge, with 116 operations each. Both corrected links also passed from the hosted dev alias. Release checklist **19/24**. [Receipt](Evidence/OPORTAL_HOSTED_DEVELOPER_API_ENTRY_LINKS_2026-12-04.md)


## 2026-12-04 — isolated Forgot and standalone Reset controls

**443/2426** verified. The accepted WEB4 run entered both standalone password fields, submitted with a valid owned token, confirmed the stored token was consumed, and signed in with the replacement password. It also opened the Forgot modal, entered an email, and received the successful acknowledgement. This adds five inventory checks. The existing replacement-password credit moved from the reset popup to the verified standalone form. The current Forgot handler and markup are byte-identical to the qualified source. The standalone form added an accessible status, a new link and revised missing-token copy. Release checklist **19/24**. [Isolated receipt](Evidence/oportal-account-recovery-2026-11-28.json)


## 2026-12-04 — standalone guest activation and recovery navigation

**438/2426** verified. Hosted Edge checked 14 controls across the standalone activation, password-reset, email-verification, and forgot-password pages. The run covers guest navigation and the email input. Activation, resend, email verification and password writes still require valid isolated fixtures. Release checklist **19/24**. [Receipt](Evidence/OPORTAL_STANDALONE_GUEST_NAV_2026-12-04.md)


## 2026-12-04 — hosted Terms and landing npm

**424/2426** verified. The hosted Terms page opened from signup in a new tab, and both return links rendered the portal landing page. The landing page's seven npm links opened the correct paths, but the npm website issued a Cloudflare challenge for all seven. The registry confirmed seven published packages. Release checklist **19/24**. [Receipt](Evidence/OPORTAL_HOSTED_TERMS_AND_LANDING_NPM_2026-12-04.md)


## 2026-12-04 — hosted Swagger and social destinations

**420/2426** verified. All seven Swagger links opened real reference pages and rendered operations from their published OpenAPI documents. Six social links reached their intended destinations. Edge denied all three X navigations, so those links remain open. No API operations were sent. Release checklist **19/24**. [Receipt](Evidence/OPORTAL_HOSTED_SWAGGER_SOCIAL_2026-12-04.md)


## 2026-12-04 — hosted ecosystem and documentation destinations

**407/2426** verified. Edge checked 54 public links from the hosted dev landing page. Fifty-three elements opened the intended HTTP 200 page in a new tab with no opener. One repeated label and URL accounts for the difference between the 53 passing elements and 52 inventory checks. The OASIS IDE Marketplace page returned 404 and is already an owner action. Release checklist **19/24**. [Receipt](Evidence/OPORTAL_HOSTED_ECOSYSTEM_LINKS_2026-12-04.md)


## 2026-12-04 — hosted landing page navigation

**355/2426** verified. Hosted Edge exercised landing section anchors, the narrow-window menu, and first-party product links. Production reached 26 of 28 expected popup destinations. The two My Avatar links passed on the hosted dev alias. Production promotion remains open. Release checklist **19/24**. [Receipt](Evidence/OPORTAL_HOSTED_LANDING_NAV_2026-12-04.md)


## 2026-12-04 — Karma Ledger pagination evidence

**323/2426** verified. The accepted isolated browser run opened Karma Ledger, loaded the older page from WEB4 and closed with the X button. The ledger markup, handler and WEB4 SDK are byte-identical at the qualified and current portal commits. Two duplicate inventory entries referred to the same filter and pagination controls, and the rendered ledger rows have no click action. All five cleanup checks passed. The new run covers the filter, refresh and direct route. Release checklist **19/24**. [Accepted CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46525905498) · [New CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47477546795)


## 2026-12-04 — personal Inventory item details

**320/2429** verified. Accepted isolated run 46328721463 opened the details of a real personal inventory item and displayed its stored name and ID. The Inventory markup and WEB4 SDK are identical at the qualified and current portal commits. The Inventory handler gained a sign-in cleanup listener. Details now count once. The STARNET catalogue and refresh controls remain open. Release checklist **19/24**. [CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46328721463)


## 2026-12-04 — isolated WEB6 Braid and Memory

**319/2429** verified. Twelve distinct AI controls passed against isolated WEB6. The browser saved and loaded the same Braid graph and recorded a personal insight that the WEB6 search API read back. Both flows returned to the portal. The retained browser and cleanup artifacts passed. After the reporter fix, the full Braid and Memory reruns passed and confirmed isolated networking, graceful exit and cleanup. Release checklist **19/24**. [Receipt](Evidence/OPORTAL_ISOLATED_WEB6_MEMORY_BRAID_2026-12-04.md)


## 2026-12-04 — hosted Developer Portal npm links

**307/2429** verified. All 26 npm links opened their intended package paths in Edge. The npm website returned an HTTP 403 Cloudflare challenge. The official registry independently confirmed that all 14 packages were published. Package-page rendering remains open. Release checklist **19/24**. [Receipt](Evidence/OPORTAL_HOSTED_NPM_LINKS_2026-12-04.md)


## 2026-12-04 — hosted API reference links

**307/2429** verified. The five targeted Developer Portal API-reference destinations opened in Edge and returned HTTP 200 from GitHub. The signed-in test credentials are still absent from the portal repository Actions secret list, so hosted account journeys remain open. Release checklist **19/24**. [Receipt](Evidence/OPORTAL_HOSTED_API_REFERENCE_LINKS_2026-12-04.md).


## 2026-12-04 — isolated Files, Wallet and Karma

**302/2429** verified. The route assertion repair at `7082b70646` passed with shipping portal `6efba6b` and immutable WEB4 `85d41ba7`. Owned isolated reads produced the Files and Wallet empty states and Karma records and stats. All three popups closed to `/portal.html`. Artifact 15912464349 confirms isolated networking, graceful API exit and all five cleanup results. The release checklist remains **19/24**. [Isolated run](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47473860096).


## 2026-12-04 — Karma and ONODE inventory corrections

**296/2429** verified. The source comparison removed unsupported Karma and ONODE entries, deduplicated the selected-node controls, and added the actual per-service commands and provider-routing actions. Existing ONODE proof still applies to the selected-node buttons. The newly listed commands remain open. Release checklist **19/24**.


## 2026-12-04 — guest auth controls and isolated verifier

**296/2430** verified. The hosted suite passed 209 checks with 82 skips, including the signed-in cases gated on missing credentials. Seven previously uncredited guest form and shared history actions are mapped to their exact passing cases. Release checklist **19/24**. [Hosted CI](https://github.com/NextGenSoftwareUK/OPORTAL-JS/actions/runs/47472714076).

The isolated Files, Wallet and Karma verifier needed its close assertions updated to the current portal home URL. The candidate is `7082b70646` on `work/oportal`. Qualification is running against the shipping portal and immutable WEB4 using the existing CI fixture. [Isolated run](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47473860096).


## 2026-12-04 — public menu navigation

**289/2430** verified, including ten menu entries across the two layouts. Edge passed all 20 desktop and phone-viewport combinations. Each entry opened its expected route and popup, and Escape returned home. Browser layout and navigation are separate from API and physical-device verification. Release checklist **19/24**. [Receipt](Evidence/OPORTAL_HOSTED_PUBLIC_MENUS_2026-12-04.md).


## 2026-12-04 — audit of breadth receipt coverage

**279/2430** verified. Added three isolated protected deep-link actions for Subscription Orders, HyperDrive routing and OAPP Launcher. Audited the existing row totals, unique isolated action mappings and 52 hosted credit assignments. The release checklist remains **19/24**. [Hosted source index](Evidence/OPORTAL_HOSTED_ACTION_INDEX_2026-12-04.md).


## 2026-12-04 — subscription, directory and catalogue receipts

**276/2430** verified, including **34** more isolated actions reconciled from successful browser runs. The evidence covers Free plan activation, app-owner views and settings, the MCP clipboard, app key rotation, Social Graph and several WEB5 catalogue actions. Paid Stripe and hosted sign-in remain open. The release checklist remains **19/24**. [Action receipts](Evidence/OPORTAL_INVENTORY_RECEIPTS_2026-12-04.md).


## 2026-12-04 — component resource delivery

**242/2430** verified. Portal dev `6efba6b` restores content-derived cache keys after the component-link changes at `a6c041f`. The regression detected the stale fragment key before the fix. Hosted byte comparison passed for the loader and fragment, and Edge opened all six newly introduced destinations with HTTP 200. Roadmap **19/24**. [Receipt](Evidence/OPORTAL_COMPONENT_RESOURCE_DELIVERY_2026-12-04.md).


## 2026-12-04 — public source links

**236/2430** verified. Portal dev `c9664ea` corrected four Developer Portal GitHub links. All four opened in fresh Edge tabs and returned HTTP 200. Sixteen SDK paths in the private STAR ODK submodule remain in the existing owner action. The release checklist remains **19/24**. [Browser receipt](Evidence/OPORTAL_PUBLIC_SOURCE_LINKS_2026-12-04.md).


## 2026-12-04 — portal actions and persisted readbacks

**232/2430** verified. Reconciled **50** more isolated actions from the Clan, Chat, Directory, Activity Feed, Celestial Map, Competition and Map browser runs. The inventory now explicitly includes tournament registration, chat send and resume, clan membership addition and saved-route rename. The release checklist remains **19/24**. [Action receipts](Evidence/OPORTAL_INVENTORY_RECEIPTS_2026-12-04.md).


## 2026-12-04 — hosted diagrams and training links

**182/2427** verified, including **12/12** Developer Portal resource links. Edge rendered ten image destinations and followed two training links to their published PDFs. The release checklist remains **19/24**. [Receipt](Evidence/OPORTAL_HOSTED_RESOURCES_2026-12-04.md).


## 2026-12-04 — browser receipt reconciliation

**170/2427** checks verified, with **34** additional isolated actions mapped to existing browser runs and the release roadmap still **19/24**. The mappings cover Avatar profile, Data writes, Messaging, NFT catalogue, ONET, ONODE, signup and signed-in Quests/Missions/Eggs deep links. Hosted and device evidence remains separate. [Action receipts](Evidence/OPORTAL_INVENTORY_RECEIPTS_2026-12-04.md).


## 2026-12-04 — HyperDrive refresh and Avatar routing

**136/2427** inventory checks are verified: 106 isolated and 30 hosted browser actions. Roadmap **19/24**. HyperDrive My routing Refresh passed against owned isolated WEB4: one additional settings GET returned HTTP 200, the settings form remained visible, and no overview GET was sent. Normal close and all five cleanup checks passed. [Isolated run](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47464206339).

The hosted guest route sweep passed **48/48** after correcting the bare Avatar alias in portal dev `add32be`. The 13 public popup and guest form routes earn navigation credit. The remaining 35 protected links passed the guest gate and await authenticated destination verification. [Hosted routing receipt](Evidence/OPORTAL_GUEST_ROUTES_2026-12-04.md).


## 2026-12-04 — first isolated receipt mappings

**122/2427** inventory actions have receipts, including 105 isolated checks and 17 hosted Developer Portal links. The source review also corrected non-shipping control names and added missing Wallet, Gifts and AI actions. The checklist remains **19/24**. OPORTAL-JS Actions still lacks the dedicated signed-in fixture secrets listed under OPORTAL-CI1. All 9/9 hosted development release redirect routes reached the configured HTTP 200 landing pages. Edge verified 12 browser destinations. Three label corrections passed on portal dev and the hosted dev alias. Seven links earned credit. Five product-specific release destinations remain open. [Release redirect receipt](Evidence/OPORTAL_DOWNLOAD_ROUTES_2026-12-04.md). All ten Postman links opened successfully in Edge and their hosted bytes matched the checkout. [Postman receipts](Evidence/OPORTAL_POSTMAN_LINKS_2026-12-04.md). No shared Atlas or payment calls were made. [Action receipts](Evidence/OPORTAL_INVENTORY_RECEIPTS_2026-12-04.md).

## 2026-12-04 — breadth inventory

The [roadmap](OPORTAL_ROADMAP.md#breadth-acceptance-inventory) now tracks **0/2438** reconciled checks against portal dev `f8da93d71862c6efa698aa823a1d7f5775123a7f`. The release checklist remains **19/24**. Existing isolated, hosted and device receipts retain their recorded scope. This update is a source inventory and makes no new API acceptance claim.

OPORTAL entries moved verbatim from [CURRENT_STATUS.md](../HyperDrive-Providers/CURRENT_STATUS.md) on 4 December 2026, newest first as they were.

## 2026-11-30 - OPORTAL isolated follow-up

Subscription Admin Analytics returned fresh WEB4 data after an interrupted refresh and tab revisit in run 46520043098. OAPP Map filter run 46517027733 preserved the saved parent and edge; renewal run 46518706892 rendered from the second actual WEB5 read. All three cleanup receipts passed. Hosted acceptance remains open. Windows disk cleanup separately restored observed free space from 11.50 GiB to 37.26 GiB.

## 2026-11-30 - Avatar Search and Karma Ledger renewal

Isolated browser tests passed for the Avatar Search directory-to-conversation handoff (46526425396) and Karma Ledger second-page read (46525905498) with real token renewal. [Evidence](../OPORTAL/OPORTAL_DIRECTORY_AND_KARMA_RENEWAL_2026-11-30.md). Hosted verification remains open.

## 2026-12-01 - OPORTAL roadmap and startup request order

The [OPORTAL roadmap](../OPORTAL/OPORTAL_ROADMAP.md) consolidates the release-facing work. Isolated browser run 46556967910 verified that the Eggs deep-link fragment was requested first, the leaderboard opened through real WEB4 and startup omitted the WEB6 SDK.

## 2026-12-01 - Sign-in while the side menu loads

Isolated run 46554995863 completed real WEB4 sign-in before the held side-menu response was released. The menu and dashboard displayed afterwards. [Evidence](../OPORTAL/OPORTAL_SIGNIN_MENU_ORDER_2026-12-01.md). Hosted timing remains open.

## 2026-12-01 - Subscription plan readiness

Isolated work verified that the plan tile waits for real WEB4 authentication and shows the current plan from one authorized read (46553972569). [Evidence](../OPORTAL/OPORTAL_PLAN_READINESS_2026-12-01.md). Hosted verification remains open.

## 2026-12-01 - HyperDrive Overview renewal

Isolated run 46552469515 verified real WEB4 status and metrics responses across renewal, one read each. [Evidence](../OPORTAL/OPORTAL_HYPERDRIVE_OVERVIEW_RENEWAL_2026-12-01.md). Hosted verification remains open.

## 2026-12-01 - HyperDrive tab links

Isolated run 46549150903 verified My routing and Data storage bookmarks, URL updates and the real WEB4 Overview read. Run 46550124538 verified one exact owned Sync deliveries response through token renewal. [Evidence](../OPORTAL/OPORTAL_HYPERDRIVE_TAB_LINKS_2026-12-01.md). Hosted verification remains open.

## 2026-12-01 - OAPP Launcher and dependency map links

Isolated browser run 46547434904 verified the exact app both through a direct Launcher permalink and from its dependency map link, with WEB5 readback. Run 46548443353 verified one WEB5 detail response across real token renewal. [Evidence](../OPORTAL/OPORTAL_LAUNCHER_PERMALINK_2026-12-01.md). Hosted verification remains open.

## 2026-12-01 - Quests, Missions and Eggs tab links

Isolated browser run 46546903677 opened the expected non-default tabs through real WEB4 and WEB5. The Eggs tab also survived reload and browser Back and Forward. [Evidence](../OPORTAL/OPORTAL_CATALOGUE_TAB_LINKS_2026-12-01.md). Hosted verification remains open.

## 2026-12-01 - My Missions grouped menu

The grouped navigation opened the exact owned WEB5 mission through My Missions and closed normally in the isolated browser run (46544835530). [Evidence](../OPORTAL/OPORTAL_MY_MISSIONS_MENU_2026-12-01.md). Hosted verification remains open.

## 2026-12-01 - Gifts and subscription renewal

Gifts send passed isolated real WEB4 browser verification across token renewal (46541043145). One native WEB4 usage response populated the subscription summary after renewal (46543102065), and one opt-out survived renewal with persisted disabled state (46542853292). [Evidence](../OPORTAL/OPORTAL_GIFTS_AND_USAGE_RENEWAL_2026-12-01.md).

## 2026-11-30 - Files, app storage, Global Search and avatar portraits

Isolated browser runs verified exact binary Files upload/download/delete across renewal (46536536006), app storage override and reset with independent WEB4 readback (46536358464), native WEB4/WEB5 Global Search during renewal (46537740380), and one shared Home/My Avatar portrait read (46537371315). [Files and storage evidence](../OPORTAL/OPORTAL_FILES_AND_APP_STORAGE_2026-11-30.md). [Search and portrait evidence](../OPORTAL/OPORTAL_SEARCH_AND_PORTRAIT_2026-11-30.md). Hosted verification remains open.

## 2026-11-30 - Provider Migration renewal

Isolated browser run 46534011123 verified one MongoDB-to-SQLite copy across token renewal, exact destination graph readback and normal close. [Evidence](../OPORTAL/OPORTAL_PROVIDER_MIGRATION_RENEWAL_2026-11-30.md). Hosted copy remains open.

## 2026-11-30 - HyperDrive settings renewal

Isolated browser run 46529929822 verified one avatar-level preference saved, read back and displayed after token renewal. [Evidence](../OPORTAL/OPORTAL_HYPERDRIVE_PREFERENCES_RENEWAL_2026-11-30.md). Hosted and global routing acceptance remain open.

## 2026-11-30 - Checkout recovery renewal

Isolated browser run 46530811894 retained the original pending checkout and displayed the provider-unavailable response after renewal, with one reconciliation and no replacement payment. [Evidence](../OPORTAL/OPORTAL_BILLING_RENEWAL_2026-11-30.md). Hosted paid verification remains open.

## 2026-11-30 - Manage billing renewal

Isolated browser run 46527314849 showed the real WEB4 503 notice after token renewal with one POST and no redirect. [Evidence](../OPORTAL/OPORTAL_BILLING_RENEWAL_2026-11-30.md). Hosted Stripe remains open.

## 2026-11-30 - Subscription retry fixes

OPORTAL dev 0bc73ec8 reloads an administrator tab when revisited after a failed refresh. The focused Analytics check failed on the preceding revision and passed on the fix. OPORTAL dev d53d6c18 preserves the overage request ID and month on retry after token renewal. The focused billing handler check contacted no payment provider. Browser acceptance for the overage retry and hosted paid billing remain open.

## 2026-11-30 - OAPP Map

Isolated browser run 46513782124 rendered the exact owned OAPP and its saved WEB5 child with their edge, then closed the map. [Evidence](../OPORTAL/OPORTAL_OAPP_MAP_2026-11-30.md). Keyboard activation passed in isolated run 46515813149. Hosted acceptance remains open.

## 2026-11-30 - Social Graph session renewal

Isolated browser run 46511692106 proved one owned contact rendered from the renewed WEB4 read and normal popup closure. Related layout measurements are in [the Social Graph evidence](../OPORTAL/OPORTAL_SOCIAL_GRAPH_2026-11-30.md).

## 2026-11-30 - Manage billing and Plans pricing error

Isolated WEB4 browser checks passed for the billing unavailable notice without redirect (46507951445) and keyboard navigation from the pricing error to My Subscriptions (46506231276). Hosted Stripe remains open.

## 2026-11-30 - Mission creation and signed-out checkout return

Isolated OPORTAL Missions passed create without optional options, exact detail, Back and Close (46497644307). A protected checkout return resumed with its original identity after Beam In (46498672831). Hosted acceptance remains open.

## 2026-11-30 - OPORTAL checkout renewal and populated Quests

Isolated shipping API browser checks passed for checkout renewal (46493634020) and owned Quest creation, exact detail, Back and Close (46493337871). Free activation persisted and showed confirmation after session renewal; dismissal remains open. See [the browser evidence](../OPORTAL/OPORTAL_FREE_ACTIVATION_2026-11-30.md).

## 2026-11-30 — Required fields and popup cache URLs

- [Holon Designer browser run 46441291975](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46441291975) exported a required custom Guid field in the actual downloaded JSON, kept built-in Id required, and let the user remove the custom field and close. All five cleanup checks passed.
- OPORTAL dev `7b35d8c390fd1bc8f7f8f418da444e1830bbe13c` references fresh markup URLs for Subscription, Subscription Admin, HyperDrive, Chain Explorer and Holon Designer. [Preview deployment 8168916993](https://oportal-nnxanuzu0-oasis-team.vercel.app) served the exact loader script and all five markup files from those URLs. The preview rewrote two unrelated billing-script query strings to their content hashes.


## 2026-11-30 — Active billing action and free-plan route

- OPORTAL dev `deec17b6610ad96193c00fbbb9909f2e614ab25f` scopes pending checkout and billing redirects to the originating portal session. Free activation now confirms the plan after the portal changes to My Subscription. The privacy suite at `9404f4e0a228db2278620a9dc18a931ace752b2f` passed same-token session replacement for both redirects and the free activation route change. [Vercel Preview](https://oportal-dtf5gk7v2-oasis-team.vercel.app) deployment `8168593046` served the exact changed script. Hosted Stripe and real free-plan confirmation UI remain open.

## 2026-11-30 — Subscription catalogue retry and OAPP Launcher reads

- OPORTAL dev `0282e6304b38485842620916ed3523043fcf0c51` uses the existing Plans retry control for an empty catalogue. The targeted regression loaded an empty result, clicked Retry and rendered an available plan. [Vercel Preview](https://oportal-7w46jn3ou-oasis-team.vercel.app) deployment `8168249680` served the matching script. The isolated WEB4 image has no Stripe catalogue and already has a real 503 error-path receipt. Recovery from an empty hosted catalogue and the paid lifecycle remain open.
- OPORTAL dev `42b2799484035f788525575e3440fb727de2082f` coalesces repeated Launcher reads for the same selection. Focused checks confirmed one pending request for repeated Refresh clicks, a new details request for a new selection and explicit retry on failure. [Published target browser run 46436642852](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46436642852) passed against real WEB5. It published one owned OAPP, read the persisted HTTP target by STARNET ID, loaded that controlled target in a separate browser tab without an opener and closed both views. WEB5 exited normally and all owned cleanup checks passed. Hosted execution and device verification remain open.

## 2026-11-30 — Binary Files browser acceptance

- [Isolated browser run 46435568875](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46435568875) verified the empty-file guard before dispatch, an owned octet-stream upload and download with exact filename and bytes, delete, an empty list and normal close. WEB4 and MongoDB were real isolated fixtures. All five cleanup checks passed. Large-file behavior and hosted acceptance remain open.

## 2026-11-30 — Subscription Admin read retries

- OPORTAL dev `ba6bf6b045510f083f311056357946c8035481ac` offers a retry for failed reads in the active admin tab. Pagination regression `4222292e5e39277f7c7a2e33a5b1b328ea214df3` retained accepted rows, retried the exact continuation and suppressed a retained callback after close. [Vercel Preview](https://oportal-17l867z78-oasis-team.vercel.app) deployment `8167030818` served matching JavaScript and HTML. The first browser run `46428809738` bypassed the isolated proxy on retry and received a hosted 401. The [corrected isolated WEB4 browser check](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46429424803) passed: ordinary access was denied, the Wizard retried one interrupted invoice GET, rendered the real result and closed. All five cleanup flags passed in artifact `15385216244`. Hosted admin verification remains open.

## 2026-11-30 — Checkout confirmation account isolation

- OPORTAL dev `9933a2979a3c2754337430f7c681073acfe8a48b` keeps confirmation scoped to the active session, including replacement events that preserve the token string. The existing privacy suite at `aa49eb37d108c6c60290fb3d6f0849d2d9fee4b4` passed both the stale-response case and the current-session subscription readback. [Vercel Preview](https://oportal-oeogwltoc-oasis-team.vercel.app) deployment `8166964680` served the exact JavaScript (SHA-256 `e98b5e25dce4416bfc6ab238acd7ce04f8061219841a0ed32f3d599d17941274`). Live Stripe lifecycle verification remains open.

## 2026-11-30 — Subscription usage summary account isolation

- OPORTAL dev `ab53fe641c7533d9a535dc3313c5467f700ebb85` invalidates the summary on account transitions and checks the current client and token before displaying usage. The session-privacy regression verified that a late response cannot restore prior usage after sign-out, an account switch during readiness cannot dispatch the old summary read, and a fresh account shows its own totals. Vercel Preview `8166899807` served matching JavaScript bytes, SHA-256 `c15b3ed86e7bd932d430fb285fa2dcb44956695c4c7f0ab6544e3d1d4e64350e`. Authenticated hosted verification remains open.

## 2026-11-30 — Subscription and HyperDrive tab accessibility

- OPORTAL dev `38b50e54f506002491c39dfcd535c86cd5bc6013` and `6798cb676e295e1850f30a49b6ed29a745f3c69c` add selected-tab semantics and manual keyboard activation in HyperDrive and Subscription. Direct checks exercised arrow wrapping, Home and End, selection and focus restoration. Arrow navigation left the active panel and requests alone. Activating Orders emitted its route event and started one load. Vercel Preview `8166799416` served all four JavaScript and HTML assets with SHA-256 hashes identical to the committed bytes. Authenticated hosted keyboard and screen-reader verification remain open. [Vercel Preview](https://oportal-44zm3odcj-oasis-team.vercel.app)

## 2026-11-30 — My Subscription schedule

- [Isolated OPORTAL browser run 46423812923](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46423812923) verified the renewal date and scheduled end in My Subscription against the same owned WEB4 subscription in both states. Manage billing remained visible. The run did not open the billing provider or charge a payment method. Artifact `15380525987` records successful owned cleanup. Hosted paid lifecycle acceptance remains open.


## 2026-11-30 — OPORTAL startup order and recovery-code acceptance

- Portal `1263cf759c1dc06cc28f405c1592b73eb914a78d` starts 7 fragment requests before sign-in readiness instead of 21. [Isolated browser run 46420567725](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46420567725) measured 441 ms to sign-in readiness and 659 ms to all components, with 0 of 39 feature requests before sign-in readiness. Real WEB4 sign-in opened the protected Orders tab. Vercel Preview `8165942750` served the matching asset. Cleanup passed. This is one isolated timing observation; hosted latency and the speedup size remain open.
- [MFA recovery-code browser run 46419428676](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46419428676) used a real owned WEB4 account. One code was consumed, the count fell by one, a fresh challenge refused reuse and the portal cleared the sign-in credential entry. Artifact `15377029447`; all five cleanup checks passed. Hosted MFA remains open.
- [Personal Usage warnings passed in 46421724965](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46421724965), artifact `15379017920`. One acknowledged save persisted the exact thresholds and preferences. A fresh reload independently read and displayed them. Email stayed off and owned cleanup passed.
- [No-charge billing passed in 46421487985](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46421487985), artifact `15380350189`. Real WEB4 found no charges. Usage displayed that result and no statement was created. Stripe was unavailable and owned cleanup passed.
- OPORTAL dev `a9a1bd6d75a6c2748976dcef66f9b6cc9e70f8a7` scopes service-worker updates to OPORTAL caches and excludes API, authenticated and private responses from storage. Focused checks passed. Vercel Preview `8166234778` served matching worker bytes (SHA-256 `afb35bd433589dcfa65ebb65c7904449f6e2465ed89aabcf18b7d5abe2485b8a`). [Installed Chrome qualification 46423322547](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46423322547) passed. Unrelated caches survived; API and private responses stayed out of the cache; known assets and exact portal HTML were served with the test origin unreachable. Browser outputs were removed. Device and hosted authenticated acceptance remain open.

## 2026-11-30 — Isolated OPORTAL billing and Fastly registry update

Usage opt-out persisted through WEB4 even with pricing unavailable ([46414700589](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46414700589)). Orders displayed the exact open and credited invoices and kept the invalid-link row visible ([46414689414](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46414689414)). Usage statements kept both rows and retry controls visible and exposed only the valid invoice link ([46417080212](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46417080212)). The OPORTAL dev preview served the matching billing asset bytes for portal `6e57383fdc2d733bc3ec6b172243fd8fba414d6f`. Hosted authenticated and paid Stripe behavior remain open.

Cross-Game Quests passed with two real owned records and only the marked row rendered ([46412476785](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46412476785)). HyperDrive routing-tab Refresh passed on shipping WEB4 ([46410806605](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46410806605)). The shared fixture removes unreachable byte-identical copies of four scenarios while retaining their active definitions.

Fastly's official local Viceroy backend adds one scoped native registry row, increasing the register to 134/163 with 29 eligibility rows. [Existing Fastly CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46383230051/job/141727097620) required 26 async and 26 sync checks plus cleanup. Managed Fastly KV remains open.

## 2026-11-29 — Data detail clipboard and JSON download accepted

CI46253647827/job141317293517 passes1/1 new DataExport journey using actual OPORTALdev225fed9ef8f3a724572d613790009b4788f0fd7d, shipping API source5a6aa7c5a93c3c7fa5ef28696a7271f81f5809ec/digestsha256:0b01d066be4b55aa5436ea130b73f009691ba0e62ccd51b686b23049688934fa and verifier6f2e1f18f64c6f94feac69ee737fcec2b9177dee. A real owned API record is browsed once; actual browser clipboard matches its ID, actual downloaded JSON exactly matches the loaded API record including Unicode and metadata key case, independent point read confirms creator/record, and Back/normal close clears handlers/buttons/status. No extra record fetch by copy/export. Accepted CRUD/search journeys were not replayed; no image rebuild.

Selected representative cohort25/25 across45source surfaces; provider baseline133/163 and registry133/133 unchanged. Whole OPORTAL, hosted/paid/AI/device and global HyperDrive gates remain open. This is loaded-record download, not a recursive backup. Archive15307196767/4279bytes/SHA256c7fbac0da3aac779685d583ad0adc529f9b59c38f2bb9ed8f45903265b64bbd0 independently verified in RAM. Exact package source/tag/digest/5assemblies verified, API health/auth/browser true, exit0; ordinary cql-api profile does not claim teaching/CQL/hosted acceptance. All owned containers/network/ephemeral DB volumes/process/DNA cleanup true; browser/cache/TLS removal steps pass. No local runtime/build/environment/database/download/result/helper. Five inactive worktrees remain removed; two active protected checkouts, latest30.63GiBfree. Shared Atlas/protected535/543 untouched; owner actions added:none.

## 2026-11-29 — Data search accepted on isolated shipping API

Data search CI46252470358/job141313612082 passes1/1 new journey against shipping image source5a6aa7c5a93c3c7fa5ef28696a7271f81f5809ec, digestsha256:0b01d066be4b55aa5436ea130b73f009691ba0e62ccd51b686b23049688934fa and OPORTALc13efb7240134ad13b06915e13426b2419124177. Real isolated Mongo verifies metadata match, hidden-filter reset, owner isolation, visible counts1/2, incomplete input without a request and actual provider-error propagation without fabricated test data;3search requests. Normal close passes. Selected representative cohort24/24 across45source surfaces; this is not whole-site100%, hosted acceptance, CQL certification or global HyperDrive acceptance. Provider baseline133/163 unchanged.

Actual typed JSON/MCP controls46248588524 pass3/3 with Core.NET10/netstandard2.1 and shipping MCP compilation. Actual physical Search tariff declaration regression46251532378 passes1/1; no pricing or deployed DNA change. The first native invocation selected the wrong image profile; the next uncovered the missing tariff whitelist declaration and stopped at Startup. Both are retained as failures, not counted as accepted. Final qualification uses the existing ordinary cql-api profile; package source/tag/digest and5assemblies verified. No resource-limit workaround, fake provider, hidden error or accepted-suite replay.

Archive15305619492 is4354bytes/SHA256d44a586424080da9f9c49caae26dcedfff1b63aed50c8ee4ef9c707e0e51c5f8; tariff archive15306710366 is290bytes/SHA25689e2091fa4c2773b846db9d2296cc219c0e6172bb7bcee2a2e183e5a07b588c8. Both independently hash-verified entirely in RAM. All owned containers/network/ephemeral DB volumes/process/DNA cleanup true; browser/cache/TLS removed. No local build/runtime/env/database/archive/output. Shared Atlas/protected535/543 untouched; owner actions added:none. Complex group parity in gRPC/GraphQL and hosted/MCP backend acceptance remain open. Prepared Data detail Copy ID/download source is separate and native acceptance remains pending.

Previous dated entries below retain their original pending state.

29 November: authenticated Data search correction in progress on work/gpt-oportal-data-search: current-avatar binding, actual error propagation and async/shallow query acquisition across REST/gRPC/GraphQL. Typed query3/3and Core.NET10/portable/MCP compile46248588524accepted. Native46250743458stopped atStartup: actual physicalSearchtariff missing from Core whitelist, all5cleanup. Core3a0225bdcorrects declaration without price/DNA change; one configuration regression and new exact image/native acceptance pending; no credit or shared Atlas calls. Portal metadata UI fixc13efb7is independently source-verified.

29 November: OPORTALdevc13efb7fixes hidden metadata search filters and aligns exact-value help. Three changed UI request conditions pass; two small temporary source/check files were removed immediately and absence verified. No native search/hosted credit;23/23selected journeys unchanged.

29 November: VercelKV owned HTTP client leak is corrected; CI46245994866passes2/2ownership controls,0skipped and owned cleanup. Source5c6570c4, verified scoped source; hosted/current-running acceptance remains separate; no hosted calls/native credit or accepted suite replay. Baseline133/163.

## 2026-11-29 — subscription tariff contract repair in qualification

Development3a2326deployed successfully to all7WEB4–WEB10services; required portable compiler46210869827passes. Subscription CI46210869769passed154ledger checks and1426WEB4application tests(154skipped), then3/445SDK cases failed at a stale27-row assertion: the legitimate explicit14operation registry produces42rows across3providers. Core6ca5ce742569274842e306f401c62421a194906aupdates only the test to pin the exact14operation contract and verify42derived rows while retaining duplicate/unknown rejection. Focused CI46212056512passes3/3failed cases,0skip, including exact-operation/complete/duplicate/unknown assertions; no production pricing/DNA/billing policy change, no native/provider replay. Full-site and global HyperDrive gates remain open.
