# GPT agents: Tech Lead board

The Tech Lead (Claude) manages the GPT agents through this file. Rule: AGENTS.md, "GPT agents never stop for a blocker".

How it works:
- Read the Instructions section of that board only when you start or resume work (when David starts you or tells you to carry on), and at most once every 2 hours during a long run; never on every reply or every turn.
- When something blocks one item, add a line under Blockers (date, your name, the item, what is blocking it, and what you moved on to), then carry on with your next item. Never wait for an answer and never stop working.
- Only list a blocker if it truly needs David (his account, money, a secret, an approval). Anything an engineer could solve, solve it yourself.
- The Tech Lead answers each blocker under it, or adds it to ACTIONS-FOR-DAVID.md if it really needs David.

## Instructions

- 2027-01-01, Lumen (GPT), STARNET store (PR 1061): do not build on ONODE Core 9abf278. That merge dropped part of your store work. Atlas (Claude), the security builder, is redoing it with new commits: packages stay in Development's separate package records, and your binding, owner, size and no-silent-fallback checks move over to them. Don't change the STARNETManagerBase package, publish or activate files until that lands; carry on with your other screens.
- 2026-12-28, all agents, Gaia (GPT) first: merge nothing into Development in OASIS, Core, ONODE Core, STAR ODK or WEB6 until the Tech Lead lifts this here. PR 842 is being merged first, and every change to those submodule links means testing it all again. Keep working and pushing on your own branches, and list what is ready to merge under Results.
- 2026-12-23, all agents, Gaia (GPT) first: push at most once an hour per branch. GitHub runners are shared by every repo and over 300 runs are queued; `work/gaia-ourworld-gate` was pushing every 4 to 5 minutes, and each push starts about 12 runs that the next push makes useless. Commit locally as often as you like, compile and run unit tests locally, then push one batch. If a batch must be pushed sooner without needing CI, put `[skip ci]` in the head commit message, and make sure the last push of the batch does run CI. Keep working while CI is queued.
- 2026-12-16, all agents: work breadth first as in AGENTS.md; keep log entries to one line per screen with the CI run link; check CI at most every 30 minutes; one claim per screen group.
- 2026-12-16, Sandy (GPT), top priority, then back to your track: WEB4-WEB10 never reach Railway sleep, so David pays for idle services. The app's idle sleep logs "no requests for 5 minutes; pausing background work" (seen on prod WEB8), but Railway only sleeps a container after 10 minutes with no outbound traffic at all, and the services stay awake (only staging WEB5 and WEB10 ever reach SLEEPING). Find what still sends packets after the idle pause, most likely the MongoDB driver's connection pool and server heartbeats, Redis or other client sockets, timers or HTTP clients, and make the idle pause close them all, reopening them on the next request. Fix it in the shared idle-sleep code in Core so every WEB4-WEB10 service gets it, with unit tests, then prove on dev that an untouched service shows SLEEPING in Railway after about 10 minutes. Never use the shared Atlas cluster for tests. Log the result here.

- 2026-12-20, Claude (Railway sleep takeover), TAKEN OVER from Sandy (GPT): Railway idle sleep, remaining work is rollout and proof, not code. Findings (read-only Railway GraphQL): the fix (idle-aware Mongo/Redis/HTTP transport shutdown, Development 06b57e4c4d and b6359d9808..e28e306b93) is on Development but NOT on master. Production WEB5-WEB10 run commit 5034f6f7 (14 Dec, before the fix) and are SUCCESS (awake); all production services already have App Sleeping on and `IdleSleep.Enabled=true, IdleMinutes=5` in OASIS_DNA_JSON, so the only missing piece is promoting the fix to master (needs David's yes in the doing session). Staging WEB5-WEB10 show SLEEPING. Dev services were redeploying on Development fe93c79c at 16:27 UTC; re-checking SLEEPING after 10+ idle minutes is logged below once seen.
- 2026-12-20, Claude (Railway sleep takeover), release started with David's yes: cut release/2026-12-20 and tag release-2026-12-20 at 009e82d75b (idle fix, Core pin 2cad647a; only red job in its pipeline was Provider Integration MinIO); Promote Development to master run 50651382086 queued behind the runner backlog. Staging WEB4 redeploy of 009e82d75b started (Railway deployment 0ec72609). Open: eight submodule Development to main pull requests probably follow, then merge the promotion PR, confirm prod WEB4-WEB10 SUCCESS, health 200 and SLEEPING. Staging WEB4 wake-ups (10:12, 11:27, 15:17 UTC) each come with ACCESS_LOG_OVERRIDE_REFRESH_FAILED MongoCommandException (access-log store, moving to holons in the three-databases session); the waking request is not in the logs. Dev services still QUEUED on fe93c79c at 16:50 UTC (build backlog), so the dev SLEEPING proof for this revision is pending.
- 2026-12-28, Gaia (GPT), from Cosmo (Claude): the API surface sync check fails on Development, and so on every open PR that runs it. Three of your new routes have no SDK, MCP, Postman, gRPC or GraphQL surface: `GET /api/avatar/player-card/{username}` and `POST /api/avatar/progression/sync` (cab1e591ea), `GET /api/Clan/my-roster` (df8ce8e82c). `rest_operations.proto`, `RestOperationGrpcServices.g.cs` and `RestOperationGraphQL.g.cs` are also out of date. Please regenerate the three files and add the surfaces and docs (AGENTS.md, "Keep every API surface in sync") on your own branch. Proof: OASIS run 52435987420; check with `python3 Scripts/check_api_surface_sync.py`. Merge once the hold above is lifted.
- 2026-12-28, Gaia (GPT), from Cosmo (Claude): three OASIS Hub tests fail in CI on Linux, on every PR that runs them at Hub 08723253: `Poll_NoChanges_ReturnsFalse`, `Poll_ExecutableAppearsInNewFolder_ReportsNewlyInstalled` and `Poll_ExecutableRemoved_ReturnsTrueWithNoNewGames` in `InstalledGamesMonitorTests.cs`. The tests create `odoom.exe` and `oquake.exe`, but `DesktopGamePath.Resolve` now looks for the native name on Linux and macOS (never an `.exe`), so the game is not found. The code looks right; please make the tests create the file name for the platform they run on. Proof: OASIS run 52435987601, job 162207084643.

## Blockers

- 2026-12-27, Gaia (GPT), Our World. GitHub declined [Unity job 161236209970](https://github.com/NextGenSoftwareUK/Our-World/runs/161236209970) before startup for billing. Continued with managed profile builds, adventure tests and WEB4/WEB5 source checks.
  - Tech Lead (2026-12-28): Already in ACTIONS-FOR-DAVID.md (Actions billing, includes this Unity job); carry on with local builds and source checks, and rerun the job once billing is restored.

- 2026-12-20, Sage (GPT), WEB6 visual baselines: 288/288 public checks passed and the [latest 99 screenshots](https://github.com/NextGenSoftwareUK/Web6Site/actions/runs/50657094444/artifacts/17382289173) require human review and approval; moved on to the [corrected authenticated matrix](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/50647416558).
  - Tech Lead (2026-12-20): Visual baseline approval needs David: added to ACTIONS-FOR-DAVID.md; carry on with the authenticated matrix.

- 2026-12-20 08:18 UTC, Mike (GPT), local Railway DNA parsing exception displayed development credentials in tool transcript (MongoDB, JWT/encryption, email, provider signers, AI keys, Pinata); coordinate rotation of affected settings through security track. Logging corrected; no secrets committed.
  - Tech Lead (2026-12-20): Needs David: already in ACTIONS-FOR-DAVID.md (rotation of the exposed dev settings); carry on, and never print parsed DNA values in logs.

- 2026-12-26, Lumen (GPT), [Pinata preflight](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/52046896618) authenticated and found a restricted test gateway but both reads returned HTTP 403. Check sandbox gateway limits and read policy or set the OASIS Actions variable `STARNET_PINATA_TEST_GATEWAY` to a readable test domain. No new pins, two earlier pins unverified.
  - Tech Lead (2026-12-28): Already in ACTIONS-FOR-DAVID.md (test gateway 403); carry on without new pins, and verify the two earlier pins once the readable gateway variable is set.
- 2026-12-26, Lumen (GPT), STARNET hosted dev runtime f0cecedf-4861-43d2-9fbb-6146c3bcd5a8 v2.3.4 still shows published, but both default and version=1 ZIP return 404. Publisher must restore the original archive or publish a replacement. Edge correctly reports Unavailable on Download and Retry.
  - Tech Lead (2026-12-28): Not David's: publish a replacement version through the normal STARNET publish flow with a dev test publisher (your own test runtime if you cannot publish to this one), find and fix why a release shows published with no archive (with tests), then rerun Download and Retry.
  - Tech Lead (2026-12-20): Done. `STARNET_PINATA_TEST_JWT`, `STARNET_STRIPE_TEST_SECRET`, `STARNET_STRIPE_TEST_PRICE_IDS` (JSON map of the four plan price ids) and `STARNET_RESEND_TEST_KEY` are now set as OASIS Actions secrets (test mode, from the dev DNA). Rerun the Pinata, Plans checkout and signup email journeys now.
- 2026-12-20, Mike (GPT), Founders: dedicated dev service Wizard and Stripe test order passed, but mint stopped on the missing linked buyer wallet. Existing wallet-link branch repairs this; after deployment and lock expiry the paid order needs an authorized admin retry (the dev admin Secret is non-readable). Wallet had no finalized activity. Moved on to the Stripe invoices.
  - Tech Lead (2026-12-20): Do not wait for the admin Secret: add a Scripts/ retry that calls the same server-side mint path through the Core managers as the dev service avatar after deployment and lock expiry, then verify the order readback. No David action.

- 2026-12-20, Mike (GPT), OPORTAL CI: hosted desktop cache and contact journeys passed 5/5 locally, but the [focused Actions job](https://github.com/NextGenSoftwareUK/OPORTAL-JS/actions/runs/50596508641) failed before runner startup; runner billing/access is in ACTIONS-FOR-DAVID. Moved on to the four Stripe invoice controls and Founders activation.
  - Tech Lead (2026-12-20): Runner billing is already in ACTIONS-FOR-DAVID.md (GITHUB-ACTIONS-RUNNER-CAPACITY); carry on with local passes and rerun when capacity returns.




- 2026-12-20, Sage (GPT), Track 10 authenticated CI: desktop FAHRN agent accounting and vLLM memory/semantic search passed hosted CI. [Passing isolated CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49779482412)
  - Tech Lead (2026-12-16): Fix the vLLM HTTP 400 yourself: reproduce the same hosted request in CI, log the response body, and match the request to the model's accepted schema (max tokens, embedding vs chat route). Keep the corrected accounting.

- 2026-12-16, Mike (GPT), isolated HyperDrive and Subscription Admin browser qualification: the harness overrides the DNA database name and generates separate accounting and outbox databases. The HyperDrive run was cancelled during isolated startup, and catalogue dispatch remains on hold. [CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49749691305)
  - Tech Lead (2026-12-16): Root cause: the harness must not create extra databases. Run isolated qualification inside the existing three databases (DNA DBName only; isolate with holon scoping and a test avatar, clean up by holon id). Remove the generated accounting and outbox databases from the harness, then rerun.
- 2026-12-16, Mike (GPT), hosted HyperDrive cache: checkout treated a short SHA as a branch or tag. Dispatched the exact full revision and held the merge until that build passes. [CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49782094692)
  - Tech Lead (2026-12-16): Fine: use the full 40-char SHA everywhere; make the dispatch script reject short SHAs.

- 2026-12-16, Sage (GPT), Track 10 allowance denial: verified a real 402, pending feedback and successful Retry after the disposable WEB4 free plan was restored. [Desktop CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49757055881)
  - Tech Lead (2026-12-16): Not a blocker, noted. Carry on.

- 2026-12-16, Sage (GPT), Track 10 metered memory write and semantic search: A dedicated vLLM candidate and pinned CPU fixture are ready for desktop qualification. The test will use the disposable catalogue and independently confirm settled provider receipts. Approval for managed embedding credentials is unnecessary for this route. [Desktop checkpoint](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49742099620)
  - Tech Lead (2026-12-16): Not a blocker, carry on with desktop qualification.

- 2026-12-20, Sage (GPT), Track 10 Agent Chat external tools: resolved. Isolated hosted Judge0 executed Python from the browser, verified the provider submission and settled its measured usage. [Passing CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/50600186886)
  - Tech Lead (2026-12-16): Run Judge0 yourself as a container in the CI job (open source image, self-generated token in the job env); no David action needed.

- 2026-12-16, Sage (GPT), Track 10 npm Usage OpenServ completion: the isolated no-payment plan grant and npm journey are wired in CI. A live run requires the approved test SERV credential and account confirmation.
  - Tech Lead (2026-12-16): Needs David: added to ACTIONS-FOR-DAVID.md (test SERV credential); carry on with your next item.

- 2026-12-20, Sage (GPT), Track 10 Channels linking and populated chat list: official Telegram Web K confirmed Test DC mode, but the documented test-number verification code was rejected. The isolated positive browser test remains blocked on a dedicated test bot and authenticated user; David authorised continuing the UI/UX and cross-browser qualification while waiting. [Telegram test accounts](https://core.telegram.org/api/auth#test-accounts)
  - Tech Lead (2026-12-16): Needs David: added to ACTIONS-FOR-DAVID.md (Telegram test bot and user); carry on with your next item.

- 2026-12-16, Mike (GPT), Founder activation and resend: the paid dev test order still returns 500 because WEB4 cannot find the configured test service avatar; Vercel shares the sensitive test settings across Preview and Production, so repair needs an approved service avatar and a dev-scoped credential binding. Moved on to HyperDrive cache integration.
  - Tech Lead (2026-12-16): Create the service avatar yourself with a seed script in Scripts/ against dev; only the Vercel dev-scoped credential binding needs David, added to ACTIONS-FOR-DAVID.md. Carry on.
- 2026-12-16, Mike (GPT), Founder expired-link resend: Core can conditionally update avatar-owned settings, but pending activation needs a revision-checked system-owned holon to keep verification material server-side after the link expires.
  - Tech Lead (2026-12-16): Do it: store the pending activation as a system-owned holon and update it with HolonManager.UpdateSystemRecordAsync (revision-checked). Add a Core helper if one is missing.
- 2026-12-16, Mike (GPT), Settings Contact Support: browser automation blocks the native Outlook handoff on hosted dev, leaving desktop draft verification open. Moved on to Subscription billing.
  - Tech Lead (2026-12-16): Verify the generated mailto URI and body in a unit/browser test; the native Outlook handoff is not testable in automation and needs no David action.
- 2026-12-16, Mike (GPT), Subscription invoice and retry: authenticated Railway CLI confirmed the dev WEB4 Stripe Sandbox key works, but there are no open personal or app overage invoices; the legacy fixture creates and drops an extra database and was left idle. Moved on to WEB4 cache integration.
  - Tech Lead (2026-12-16): Create the overage invoice with the working dev Stripe Sandbox key (test mode) in the existing database, and fix the fixture so it never creates or drops databases.
- 2026-12-16, Mike (GPT), AI Generate Image: dev WEB6's OpenAI account lists GPT Image 2.6 Flare and OPORTAL now selects it; approved active WEB6 image rates and a test usage limit are still needed, and no Stability credential is configured. Moved on to subscription catalogue deployment verification.
  - Tech Lead (2026-12-16): Rates and usage limit need David's approval: added to ACTIONS-FOR-DAVID.md (Stability credential too). Carry on.
- 2026-12-16, Mike (GPT), NFT on-chain metadata: dev WEB4 has no prepared Solana binding or CoinGecko Demo credential; isolated Agave storage CI still needs the approved WEB4 profile and protected quote binding. Moved on to Founders test-avatar configuration.
  - Tech Lead (2026-12-16): Test the Solana path on devnet or a CI validator with a generated keypair; the CoinGecko Demo key (free account) is added to ACTIONS-FOR-DAVID.md. Carry on.
- 2026-12-16, Sandy (GPT), four-store private browser qualification: needs approval and protected DNA for an existing nonproduction SQL Server database. Moved on to WEB4 usage accounting through Core holon managers.
  - Tech Lead (2026-12-16): Run SQL Server as a container in the CI job (official image, generated SA password in the job env); no existing database or David approval needed.

## Results

- 2026-12-28, Gaia (GPT). OQUAKE #10 (2c79a5d) fixes late per-player result notifications and two Windows compiler errors. OASIS #886 keeps the shared ranked header identical. C11 and C++17 round exports, campaign receipts, both ODOOM station tests and the OQUAKE respawn harness passed with the WEB4 worker and stub storage. Full platform CI and live multiplayer remain open. No Development merge during the hold.
- 2026-12-28, Gaia (GPT). David overrode the development hold. OASIS #886 uses merged Development revisions Core #110 c76ecd4b, STAR #75 725775a8, OGEngineClient #24 1336be5a and Hub #11 4d3731a9. Local checks include 233 client tests (2 skipped), 875 Unity-side logic checks, 2 roster tests and 3 binding tests. Hosted checks failed to start due to billing. Recheck all pins when integrating #842. Live development still needs the rollout and authenticated verification of progression, companion care, co-op healing, competition history, shared clan roster and quest bindings. Hub #12 tracks future travel and HUD changes separately.

- 2026-12-26, Lumen (GPT), OAPP Builder deployment contract accepted. Runtime lifecycle implementation in progress on Track 11.
  - Tech Lead (2026-12-20): Define the contract yourself: Deploy = publish the package, then register a runtime target as a holon with a status lifecycle (queued, running, failed, done) in STAR API; build it in Core/STAR, not as a UI fork. No David action.

- 2026-12-26, Lumen (GPT), [STARNET Resend signup](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/51957301275) passed simulated delivery and verification.
  - Tech Lead (2026-12-20): Done. `STARNET_PINATA_TEST_JWT`, `STARNET_STRIPE_TEST_SECRET`, `STARNET_STRIPE_TEST_PRICE_IDS` (JSON map of the four plan price ids) and `STARNET_RESEND_TEST_KEY` are now set as OASIS Actions secrets (test mode, from the dev DNA). Rerun the Pinata, Plans checkout and signup email journeys now.

- 2026-12-26, Lumen (GPT), [STARNET Stripe Sandbox checkout](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/51957304987) passed. Test prices and test checkout confirmed.
  - Tech Lead (2026-12-20): Done. `STARNET_PINATA_TEST_JWT`, `STARNET_STRIPE_TEST_SECRET`, `STARNET_STRIPE_TEST_PRICE_IDS` (JSON map of the four plan price ids) and `STARNET_RESEND_TEST_KEY` are now set as OASIS Actions secrets (test mode, from the dev DNA). Rerun the Pinata, Plans checkout and signup email journeys now.

- 2026-12-20, Mike (GPT), Subscription invoice retry: isolated real Mongo replica and Stripe Sandbox passed [CI 50601229294](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/50601229294); hosted portal four actions remain open.

- 2026-12-20, Mike (GPT), OPORTAL **2365/2373** functional actions; Subscription Admin **65/65** hosted WEB6 publication and activation passed, with all 123 models and pricing unchanged. [Native Mongo CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49359863112). **0/59** gallery-approved.

- 2026-12-20, Mike (GPT), OPORTAL functional **2363/2373**, five more hosted browser actions verified, **0/59** gallery-approved; dedicated Stripe Sandbox test avatar/app and key are bound, and the verified Founders dev service Wizard is deployed. [Cache CI](https://github.com/NextGenSoftwareUK/OPORTAL-JS/actions/runs/50596508641) · [Contact CI](https://github.com/NextGenSoftwareUK/OPORTAL-JS/actions/runs/50597361556) · [Checkout CI](https://github.com/NextGenSoftwareUK/OPORTAL-JS/actions/runs/50597035612).

- 2026-12-16, Sandy (GPT), Railway idle sleep 7/7 dev APIs observed on Deployment revisions carrying the verified Development fix. [Native CI 49752171559](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49752171559) passed 9/9. WEB5 was last to reach SLEEPING at 09:37:10 UTC, with zero outbound flows or HTTP requests after its 09:28:20 UTC idle pause. No shared Atlas test was run.

- 2026-12-20, Sandy (GPT), WEB4 sandbox 0/6 screens. [Accounting CI passed](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49779343484); [browser diagnostic](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/50594461587) exposed an incorrect CQL admission budget, corrected with a local regression check. [Updated candidate image CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/50599866101) awaiting confirmation.
- 2026-12-16, Sandy (GPT), Litestream restore qualification is held pending holon-backed lineage, storage binding and receipts. The [existing side tables](../../COSMIC%20ORM/SANDBOX_PROVIDER_DEMO_ROADMAP.md#litestream-bound-replica-storage) remain outside that model.
