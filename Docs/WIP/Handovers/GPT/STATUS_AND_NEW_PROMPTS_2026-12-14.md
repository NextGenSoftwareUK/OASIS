# GPT agents: status, "100% done?" checks, E2E history and two new prompts (14 December 2026)

Research only, from `origin/*` after `git fetch` on 14 December 2026, plus the local checkouts in `C:\Source`. No `gh` calls were used for this file. Figures are quoted from the work logs, not re-verified.

## Part A. The three GPT (Codex) agents

`GPT_AGENT_PROMPTS.md` lists two GPT agents plus the "OPORTAL agent". The claims branch and the team scorecard show the three names: Sandy (track 9), Mira (track 4) and Mike (OPORTAL). The claims log holds about 607 Sandy, 343 Mira and 700 Mike commits since 4 December. Sandy and Mira commit under the `David Ellams` git identity (the message ends with the agent name); Mike commits as `Mike (GPT)`.

### Sandy (GPT): MASTER_ROADMAP track 9, WEB4 CQL sandbox on every provider
- **Assignment:** the WEB4 CQL sandbox working end to end for every provider (API, browser, original-owner private paired browser, replica). Transferred from the Tech Lead on 4 December (`claim: transfer WEB4 CQL sandbox track 9 to Sandy (GPT)`). Ledger: `Docs/WIP/COSMIC ORM/GPT_SANDBOX_TRACK_9_LEDGER.md`; roadmap `SANDBOX_PROVIDER_DEMO_ROADMAP.md`.
- **Done (Development, MASTER_ROADMAP row 9):** 196/226 providers (it was 62/226 on 4 December, 115/226 on 5 December). Expanded browser routing 176/226 plus 5 extra identities; typed CQL 190/226; browser SQL 95/226; real WEB6 Ask 17/226; 17/226 have receipts across all browser categories; the complete same-record browser journey is verified for 3/226. Scorecard rating: Meets (15 real fixes on 5 December).
- **In progress (14 December claims):** Connext real WEB6 Ask, PostgreSQL/RavenDB/Litestream/Upstash transaction-bound replica delivery, MotherDuck bounded hosted reader, Mapbox tariff admission, zkSync SSO and Monad browser SQL, and "Show progress, timeouts and retry in the WEB4 and WEB6 sandboxes" (branch `work/sandy-track9-wait-feedback`, 1 ahead / 2 behind Development). The same change is sitting uncommitted in `C:\Source\Web4Site` (`web4-sandbox.html`, `cql-playground.js`, `cql-ask.js`) and `C:\Source\Web6Site` (`web6-sandbox.html`, +180/-32 lines) working trees. 254 `sandy-track9-*` branches exist; many are 1 to 31 commits ahead of Development and unmerged (for example `sandy-track9-connext-ask` 18 ahead / 248 behind, `sandy-track9-hosted-runtime-ci` 31 ahead / 72 behind).
- **Blocked:** 30 historical providers need credentialed or hosted sources only David can give (listed with exact prerequisites in `ACTIONS-FOR-DAVID.md`; for example the original owner's prepared browser session for the private paired-browser gate, the hosted Supabase source, the TRON reader secret). Follow-up from the scorecard: the Nostr 503 retry still needs a log line, a unit test and a comment.

### Mira (GPT): MASTER_ROADMAP track 4, import and virtual mapping on every provider
- **Assignment:** native data import and general virtual holon mapping on every provider (denominator 240 provider projects). Ledger `Docs/WIP/COSMIC ORM/GPT_TRACK4_IMPORT_VIRTUAL_MAPPING_LEDGER.md`.
- **Done (Development, row 4):** inventory 240/240; caller-supplied native import registration 214/240; general virtual mapping 214/240; providers with scoped real-engine evidence 212/240; cited exclusions 17/240. The 5 December scorecard said "Too early" (about 6 items claimed, none verified); the later ledger shows 212/240 with receipts. Not re-rated since.
- **In progress (13 December, last claims):** MongoDB native import connection and source guard coverage, ActivityPub public status selection guard coverage, the Polybase and Reservoir hosted-retirement scope clarification. Branch `work/mira-track4` is 221 ahead / 219 behind Development (large, diverged, unmerged). 11 applicable projects await evidence (240 - 212 - 17).
- **Blocked:** hosted acceptance for several providers needs accounts (recorded as "hosted acceptance remains separate" in the ledger and in ACTIONS-FOR-DAVID). No agent-side blocker recorded. Mira has no claims after 13 December.

### Mike (GPT): OPORTAL portal, every screen, popup and action end to end
- **Assignment:** `Docs/WIP/OPORTAL/OPORTAL_ROADMAP.md`, breadth first; evidence in `Docs/WIP/OPORTAL/Evidence/`. Product changes go to OPORTAL-JS dev; verification on scoped OASIS task branches.
- **Done:** release checklist 19/24. Developer Portal 1154/1160 actions; Subscription 61/66; `index.html` 108/108, `portal.html` 16/16, TermsOfService 3/3. Roadmap "Remaining breadth checks" total: 15 open (updated 6 December). 13 December: Vercel build inputs restored, five companion controls closed, Developer Contact desktop handoff, Settings Contact Support Outlook draft verified. 14 December: hosted WEB6 rejection and Founder handoff recorded (`6d3b3ee10a`).
- **In progress (14 December):** native HyperDrive read-through memory cache for OPORTAL (claimed 16:04), and the Atlas-compatible WEB6 catalogue namespace lookup (branch `work/mike-web6-atlas-namespace`, 4 ahead of Development, 0 behind, CI repair recorded; not yet merged).
- **Blocked:** (1) hosted dev WEB6 catalogue publish: Atlas returned Mongo command code 8000 during write observation (the namespace repair is the fix under test; 2 Subscription Admin items depend on it); (2) Founder activation: hosted dev Founders returns HTTP 503 from its Redis-backed config, and fresh and expired keys in a controlled mailbox are needed (2 items); (3) AI Generate Image needs an approved image unit published and provider readiness (1); (4) Stripe Sandbox overage invoices (5 Subscription items); (5) the HyperDrive read-cache (3) waits on the native capability being in Development. Several 404 or NXDOMAIN public link destinations are with David in ACTIONS-FOR-DAVID.
- **Scorecard:** Meets (provisional); not re-rated since 5 December.

Cleanup note for the Tech Lead: unmerged agent branches are numerous (254 for Sandy alone). `Scripts/branch_cleanup.sh` is the dry-run tool.

## Part B. "100% done?" verdicts

| Area | Verdict | Evidence |
|---|---|---|
| COSMIC CQL | **Mostly** | Track 1 core parity matrix 168/168 (done 1 December). Track 2 extensions 9/13 (X07 needs a KMS account from David; X10 hosted on hold; X10a and X10b not built). Track 3 native CQL CI-verified on 201/233 providers. Phase 2a (SQL and Ask endpoints) done. Open per `CQL_COMPLETION_ROADMAP.md`: universal database-first mapping, full/virtual/hybrid workflows, direct raw-source LINQ, hosted acceptance. Full EF/NHibernate parity on every provider is not complete. |
| HyperDrive | **Mostly** | Track 5: 408/489 cells (163 storage providers x 3 features). CI proves 408 of 411 cells for 137 providers. Not proven: BigQuery (emulator refuses MERGE), about 15 hosted-only providers needing test accounts, 8 providers that refuse holon writes (written reasons), DuckDB save-acknowledgement regression. 77 to 118 providers are not yet in the matrix at all (master list: 240 providers). |
| Providers (completeness) | **Mostly (static) / Not done (end to end)** | Track 6: 11380/12210 methods done (7 December; 573 of the 830 open are written but held out until CI proves them). E2E tests passed in CI: 12/11909. Track 7 TestHarness 121/145. |
| OPORTAL | **Mostly** | Release checklist 19/24; Developer Portal 1154/1160; Subscription 61/66; 15 open breadth checks (hosted Atlas 8000, Founders 503, Stripe Sandbox invoices, image generation, HyperDrive read cache). The roadmap was last updated 6 December; later logs are in claims. |
| WEB4 sandbox (`C:\Source\Web4Site\web4-sandbox.html`) | **Mostly** | CQL tab: 196/226 providers verified (17/226 with every browser category; same-record journey 3/226). Real-browser CI exists (`qualify-web4-sandbox-browser.yml`, `sandbox-startup-browser.cjs`). Other tabs (`hyperdrive`, `failover`, `cosmic`, `import`, `ask`) have no recorded browser evidence in the logs. 30 providers need David. The wait-state change is uncommitted. |
| HoloNET sandbox | **Not done** | `HOLONET_SANDBOX_WORK_LOG.md`: written, not deployed or live-confirmed. The standalone service exists on Railway dev (cold first write about 16 s, warm 0.6 s). WEB4 mode needs `OASIS_SANDBOX_HOLONET=true` on dev WEB4 (Tech Lead to set); visitor writes, HyperNET and the memory and processor impact are not shown on the live conductor; the side-by-side prototype is waiting on its owner. |

OASISDocs (`C:\Source\OASISDocs`) holds investor and private documents only (decks, Security, Clients); it has no status or scorecard files. The status sources are the OASIS repo files above and `Docs/WIP/Team/TEAM_SCORECARD.md` (last review 5 December).

Note: `Docs/MASTER_ROADMAP.md` says "Last updated: 2026-12-02" while its rows carry later figures.

## Part C. End-to-end testing history for the WEB6 sandbox and the STARNET store

**Headline: there has never been a full "every action on every screen works end to end" verification of either the WEB6 sandbox or the STARNET store. Neither has a browser test suite.**

### WEB6 sandbox
- Files: `C:\Source\Web6Site\web6-sandbox.html` (87,511 bytes, branch `main`, uncommitted changes of +180/-32 lines for wait feedback) and its copy `C:\Source\OASIS\Oportal-DevPortal\sandbox\index.html` (75,437 bytes). The two **differ**: the OASIS copy is an older version of the same page.
- Evidence found: `END_TO_END_DEMO_PLAN.md` (28 November) lists "WEB6 sandbox: to be made fully working end to end" with "to start". `WEBSITE_AUDIT_WORK_LOG.md` records a syntax error (an unescaped apostrophe, 4 December, `87b249e`) that **stopped the whole sandbox script** in the published page; that alone shows no automated browser test ran on it. `Scripts/demo_readiness_check.py` only checks that the page answers HTTP. `sandbox.web6.oasisomniverse.one` DNS was an open David action in November. `Web6Site` has no test script or Playwright dependency. WEB6 Ask has real-model CI proofs (`owned_sandbox_ask.py`, 17/226), but those test the WEB4 CQL sandbox's Ask feature, not the WEB6 page.
- Screens (tabs, `sw('...')`) and actions in the page (from the HTML):
  - Header: Sign in (`signIn()`); the wait/retry bar (`#sandbox-wait`, `#sandbox-retry`) is new and uncommitted.
  - Agent Chat: Send (`agentSend`), New conversation (`agentReset`), per-reply thumbs up and down (`agentRate`).
  - Channels: Create grant, Generate link code, My linked chats.
  - Schedules: Create schedule grant, Create schedule, My schedules.
  - vs Router and Hermes: static comparison.
  - Platform: Run Readiness Check (`loadPlatformOverview`; calls `/v1/health`, `/v1/models`, `/v1/providers`, `/v1/openserv/models`, `/v1/reasoning-network/agents`).
  - BRAID: 1 Fetch Graph, 2 Solve with BRAID.
  - FAHRN + OpenServ: Load OpenServ Catalog, List Agents, Estimate Cost, Solve Now.
  - Memory Hierarchy: Load Earth Holon, Create User Holon, Write Memory, Semantic Search, Propagate Up.
  - Cost Comparison: Calculate.
  - npm Usage: code samples.
- **No E2E evidence for any of the 10 tabs or about 25 actions.** Backend base: dev WEB6 `https://dev.api.web6.oasisomniverse.one`, with dev WEB4 `https://dev.api.web4.oasisomniverse.one` for sign-in and sessions.

### STARNET store
- Code: `C:\Source\STARNET` (React, TypeScript, Material UI; Vercel). `STARNETSite` is a static placeholder. Docs: `Docs/Devs/STARNET_APP_STORE_GUIDE.md`, `Docs/STARNET_WEB_UI_OVERVIEW.md`, `Docs/Devs/TUTORIALS/STARNET_WEB_UI_BASICS.md`. The last commits were 24 November (polish pass) and 9 December (messaging push).
- Existing tests: `scripts/smoke-star.js` (an API-level script that signs in a real avatar through the WEB4 SDK and calls the STARNET (WEB5) APIs the store uses, loading `registry.tsx` so it covers what the UI calls; prints `N/M passed`; needs `OASIS_USER` and `OASIS_PASS`); and two Jest tests (`MessagingPage.test.tsx`, `messagingPush.test.ts`). No run results with dates or pass counts are recorded anywhere I could find. No Playwright or other browser tests. `END_TO_END_DEMO_PLAN.md` (28 November) says "store live and polished; OPORTAL-standard pass under way".
- Screens (routes in `src/App.tsx`): `/store` (StorePage), `/dashboard` (My Creations, sign-in), 24 holon catalogues each with list (`CatalogPage`) and detail (`HolonDetailPage`, `/:id`): OAPPs, Templates, Quests, Missions, Chapters, Games, NFTs, GeoNFTs, Geo HotSpots, Inventory Items, Celestial Bodies, Celestial Spaces, Parks, Holons, Zomes, Runtimes, Libraries, Plugins, Celestial Body / Holon / Zome MetaData; plus `/oapp-builder`, `/quest-builder` and `/quest-builder/:id`, `/nfts/mint`, `/competition`, `/star-cli`, `/subscription/plans`, `/subscription/success`, `/settings`, `/messaging`, `/contact`, `/avatar/signin`, `/avatar/signup`, OPORTAL hand-off pages (karma, avatars, my data, and others), and the 404 page.
- Dialogs and actions: `HolonFormDialog` (create, edit), `PublishRuntimeDialog`, `AddDependencyDialog`, publish, download, deactivate and the Mine/deactivated filter, Smart Bricks package download and dependency edit (21 November commit), STAR CLI command display (`cliCommands.ts`), subscription checkout, messaging (offline-first, push toggle).
- **No E2E evidence for any screen action.** The smoke script covers APIs only, not the UI.

### Model to extend
`C:\Source\OPORTAL-JS\tests\e2e` is a real Playwright suite (specs: auth-forms, data-modal-preview, history, landing, links-images, mobile, security-hardening, session-storage, side-nav, signed-in; `auth.setup.js`, `helpers.js`, `nav-items.js`, `cleanup-ci.mjs`, `summarize-ci.mjs`, `serve.js`; desktop and mobile projects; JSON report). No dated pass counts are recorded here. CI browser harnesses for the WEB4 sandbox are `Scripts/TestHosts/Fixtures/sandbox-startup-browser.cjs` and `Scripts/Sandbox/Verify-CqlProtectedPreviewBrowser.cjs`; Web4Site has Node unit tests (`sandbox-api.test.cjs`, `web4-session.test.cjs`, `web4-tabs.test.cjs`, and about 30 CQL parser tests).

## Part D. Two new prompts for GPT (Codex) agents

Both prompts follow `GPT_AGENT_PROMPTS.md`. Neither track is in `MASTER_ROADMAP.md` yet: the first thing each agent does is add its row (numbers 10 and 11 are free).

### Prompt 1: WEB6 sandbox end-to-end audit and fix

```
Read AGENTS.md at the repo root and follow it. You own a new MASTER_ROADMAP track 10: a full end-to-end audit and fix of the WEB6 sandbox. Add the row to Docs/MASTER_ROADMAP.md (origin/Development) first, with progress written as done/total, and keep a work log at Docs/WIP/Sandbox/WEB6_SANDBOX_E2E_WORK_LOG.md (create it).

Goal: every screen and every action of the WEB6 sandbox works end to end against the dev WEB6 and dev WEB4 APIs, and a real browser test proves it in CI. There has never been such a verification: no browser tests exist, and a one-character syntax error once stopped the whole page script (Web6Site commit 87b249e, 4 December 2026).

Files:
- Page: C:\Source\Web6Site\web6-sandbox.html (repo NextGenSoftwareUK/Web6Site, branch main). It has uncommitted wait-feedback changes (+180/-32) from Sandy (GPT), whose claim is "Show progress, timeouts and retry in the WEB4 and WEB6 sandboxes" (branch work/sandy-track9-wait-feedback in OASIS). Read WORK-CLAIMS.md first, coordinate with Sandy through the claims branch, and build on that work rather than redoing it. Do not discard it.
- Copy: C:\Source\OASIS\Oportal-DevPortal\sandbox\index.html is an older, different version of the same page. Decide the one source of truth, make the copy identical or remove it, and record the decision.
- Backends: dev WEB6 https://dev.api.web6.oasisomniverse.one and dev WEB4 https://dev.api.web4.oasisomniverse.one (sign-in and sessions). Never production, never the shared Atlas cluster (read the Shared MongoDB Atlas test isolation section of AGENTS.md).
- Existing tests to extend and patterns to copy: C:\Source\OPORTAL-JS\tests\e2e (Playwright: playwright.config.js, auth.setup.js, helpers.js, CI summary scripts, desktop and mobile projects); Scripts/TestHosts/Fixtures/sandbox-startup-browser.cjs and .github/workflows/qualify-web4-sandbox-browser.yml (the CI shape for the WEB4 sandbox browser); the Node tests in C:\Source\Web4Site (sandbox-api.test.cjs, web4-session.test.cjs, web4-tabs.test.cjs).

Step 1, inventory (first, in the work log, as a table in done/total form). Every tab and action of web6-sandbox.html:
- Header: Sign in (signIn), wait and retry bar.
- Agent Chat: Send (agentSend, streaming via /v1/complete/stream), New conversation (agentReset), thumbs up and down (agentRate).
- Channels: Create grant, Generate link code, My linked chats.
- Schedules: Create schedule grant, Create schedule, My schedules.
- vs Router and Hermes: static comparison (check the claims and links).
- Platform: Run Readiness Check (/v1/health, /v1/models, /v1/providers, /v1/openserv/models, /v1/reasoning-network/agents).
- BRAID: 1 Fetch Graph, 2 Solve with BRAID.
- FAHRN + OpenServ: Load OpenServ Catalog, List Agents, Estimate Cost, Solve Now.
- Memory Hierarchy: Load Earth Holon, Create User Holon, Write Memory, Semantic Search, Propagate Up.
- Cost Comparison: Calculate.
- npm Usage: every code sample must run as written against the published @oasisomniverse/web6-api.
- Plus every link, anonymous and signed-in states, mobile layout, and every error state (API down, 401, no allowance or 402, 429, timeout).
Add anything you find that is not on this list.

Step 2, audit. Run every action against the real dev APIs (a throwaway avatar per run; clean up what you create). For each: it opens, loads real data, performs the action, shows the result, and any write is read back independently. Record a defects table in the work log (id, screen, action, symptom, root cause, fix, test, state). Known gaps to check first: the AI allowance for dev WEB6 Ask is an open David action (see ACTIONS-FOR-DAVID.md); Mike (GPT) is fixing the dev Atlas catalogue write error (branch work/mike-web6-atlas-namespace) and publishing the WEB6 catalogue, so coordinate with him before touching it.

Step 3, fix every defect at its root cause (AGENTS.md: no hacks, fallbacks or silent catches; use real errors; fix the layer that broke the invariant, whether the page, the WEB6 API or the SDK). Fix the page in Web6Site and the API in OASIS. Every fixed defect gets a regression test.

Step 4, tests. Add a Playwright suite for the sandbox (own folder in Web6Site, modelled on OPORTAL-JS/tests/e2e) with one spec per tab covering every action in the inventory, desktop and mobile. Run it in CI (a workflow in the OASIS repo or in Web6Site) against dev WEB6 and dev WEB4 with a pinned browser version, a JSON report and traces on failure. Tests are real: no mocks of WEB6 or WEB4, no silent skips (a missing key fails the test), and no tests that pass when the page script throws (fail on any console error or uncaught exception). Also add a static check that the page script parses, so the 4 December failure cannot recur. Do not run heavy or long loops against dev more than needed; follow the GitHub API rule (no gh run watch; one gh run view per run at most every 10 minutes).

Step 5, the wait-state rule from AGENTS.md ("Every UI shows what it is doing while it waits"): every action that can take more than about a second shows a spinner or progress bar straight away and disables its button; shows a status message for each real stage (for example "Signing in...", "Waking the service...", "Running the agent...", "Saving to memory...", "Done"), driven from the real state rather than timers; says up front when a first call can be slow (a sleeping service or cold start) with the expected wait; shows elapsed time; keeps the client timeout above the real worst case; and on failure shows a clear error with a Retry. Each of these is a test assertion: the busy indicator appears, the button is disabled, the stage text changes, the error shows with a Retry.

Step 6, keep surfaces in sync. If you add, change or remove any endpoint or tool: REST, gRPC and GraphQL, the npm SDKs (@oasisomniverse/web4-api to web10-api, with .d.ts and tests), MCP tools (and the WEB6 MCP tool catalogue), Postman collections, and the docs (Docs/Devs/API Documentation, OASISDocsWebsite, OASISLearnWebsite) all change together. Keep Docs/Devs/API Documentation/WEB6 and the sandbox docs correct.

Before each item: git fetch origin claims, read WORK-CLAIMS.md, claim it with a commit "claim: <item> [skip ci]" pushed to claims only. Never take an item claimed by someone else. Claude sessions own tracks 2, 3, 5, 6 and 7; GPT agents own tracks 4 and 9 and the OPORTAL roadmap.

Rules:
- Work until every inventory row is done/total, with a passing CI browser run on the final commit. Do not stop to wait for CI or deploys; work on the next item meanwhile.
- Breadth first: get every action working end to end before any edge-case or hardening work.
- Real APIs and real clients only: no stubs, mocks or skipped tests. Never test against the shared Atlas cluster. Never make real payments (Stripe test mode only).
- Work on your own branch; push to Development at most every 30 minutes, as one batch. Docs go on Development and master. Update the work log and the MASTER_ROADMAP row in the same push as the work.
- Never put secrets, tokens, passwords or credentials in chat, source, logs or evidence; use the repo's secret handling. Any test credentials are created for the test and recorded only in seed or example-config files.
- Anything only David can give (accounts, keys, decisions, DNS): add it to Docs/WIP/Release and Status/ACTIONS-FOR-DAVID.md first (context, steps, reason, status and date, links; never secrets), then move on to the next item.
- Never use PowerShell. Clean up your own bin, obj, node_modules installed for tests, browser profiles, containers, throwaway avatars and worktrees. Report what was cleaned up.
- Report progress as done/total.
```

### Prompt 2: STARNET store end-to-end audit and fix

```
Read AGENTS.md at the repo root and follow it. You own a new MASTER_ROADMAP track 11: a full end-to-end audit and fix of the STARNET store web app (C:\Source\STARNET, repo NextGenSoftwareUK/STARNET, React and TypeScript, deployed on Vercel). Add the row to Docs/MASTER_ROADMAP.md (origin/Development) first, with progress as done/total, and keep a work log at Docs/WIP/STARNET/STARNET_STORE_E2E_WORK_LOG.md (create it).

Goal: every screen and every action of the STARNET store works end to end against the real dev WEB4 and STAR (WEB5) APIs, proven by real browser tests in CI. There has never been such a verification. The only tests today are an API-level smoke script (scripts/smoke-star.js, which signs in a real avatar and calls the STAR and WEB4 APIs the store uses, with no dated results recorded) and two Jest tests (src/pages/MessagingPage.test.tsx, src/oasis/messagingPush.test.ts). There are no browser tests.

Sources: docs Docs/Devs/STARNET_APP_STORE_GUIDE.md, Docs/STARNET_WEB_UI_OVERVIEW.md, Docs/Devs/TUTORIALS/STARNET_WEB_UI_BASICS.md; the SDKs @oasisomniverse/web4-api and @oasisomniverse/web5-api. Environment hosts come from src/config/env.ts (REACT_APP_STAR_HOST and REACT_APP_WEB4_HOST); point them at the dev APIs, never production, never the shared Atlas cluster (see the Shared MongoDB Atlas test isolation section of AGENTS.md).

Existing tests to extend and patterns to copy: scripts/smoke-star.js (keep it, make it write a dated report and run in CI); C:\Source\OPORTAL-JS\tests\e2e (a Playwright suite: playwright.config.js, auth.setup.js, helpers.js, nav-items.js, CI summary and cleanup scripts, desktop and mobile projects); Scripts/TestHosts/Fixtures/portal-startup-browser.cjs and .github/workflows/oportal-web5-startup-qualification.yml (a CI shape for a browser against a real owned WEB4 and WEB5 startup).

Step 1, inventory (first, in the work log, as a table in done/total form). Every screen, popup, menu item and action, from src/App.tsx and src/starnet:
- /store (StorePage) and the navigation, search and group menus.
- /dashboard (My Creations; sign-in required).
- 24 holon catalogues, each with list (CatalogPage: filters, Mine, deactivated filter, paging, search) and detail (HolonDetailPage, /:id), from src/starnet/registry.tsx: OAPPs, Templates, Quests, Missions, Chapters, Games, NFTs, GeoNFTs, Geo HotSpots, Inventory Items, Celestial Bodies, Celestial Spaces, Parks, Holons, Zomes, Runtimes, Libraries, Plugins, Celestial Body MetaData, Holon MetaData, Zome MetaData (and any other registered type).
- Dialogs and actions on them: HolonFormDialog create and edit, Publish, PublishRuntimeDialog, AddDependencyDialog, Download (including Smart Bricks package download and dependency edit), Deactivate and Reactivate, Delete, Clone or Install where present, CLI command display (cliCommands.ts), HolonCard actions.
- /oapp-builder, /quest-builder and /quest-builder/:id, /nfts/mint, /competition, /star-cli, /subscription/plans and /subscription/success (Stripe test mode only; never a real payment), /settings, /messaging (offline-first messaging, push toggle, service worker), /contact, /avatar/signin and /avatar/signup, the OPORTAL hand-off pages (karma, avatars, my data) and every redirect (/home, /starnet-store, /chat, /messages, /metadata, /star-plugins), and the 404 page.
- Anonymous versus signed-in states, mobile layout, and every error state (API down, 401, 403, empty catalogues, slow responses).
Add anything you find that is not on this list.

Step 2, audit. Run every action against the real dev APIs with a throwaway avatar; clean up everything you create. For each: it opens, loads real data, performs the action, shows the result, and every write (create, edit, publish, deactivate, delete, mint, send) is read back independently through the API. Record a defects table in the work log (id, screen, action, symptom, root cause, fix, test, state).

Step 3, fix every defect at its root cause (AGENTS.md: no hacks, fallbacks or silent catches; use real errors; fix the layer that broke the invariant, whether the store, the STAR WEB5 API, WEB4 or the SDK). Every fix gets a regression test.

Step 4, tests. Add a Playwright suite (own folder in STARNET, modelled on OPORTAL-JS/tests/e2e) with one spec per screen group covering every action in the inventory, with desktop and mobile projects. Run it in CI against dev (or an owned WEB4 and WEB5 started in the runner, as in the OPORTAL startup qualification) with a pinned browser, a JSON report and traces on failure. Tests are real: no mocks of the APIs, no silent skips (a missing key or credential fails the test), and fail on any console error or uncaught exception. Extend scripts/smoke-star.js to cover every holon type's list, detail, create, update, publish, download and delete round trip. Follow the GitHub API rule (no gh run watch; one gh run view per run at most every 10 minutes).

Step 5, the wait-state rule from AGENTS.md ("Every UI shows what it is doing while it waits"): every action that can take more than about a second (catalogue loads, publish, download, package build, mint, sign-in, checkout) shows a spinner or progress bar straight away and disables its button; shows a status message for each real stage (for example "Signing in...", "Loading the catalogue...", "Uploading the package...", "Publishing to STARNET...", "Done"), driven from real state (a status endpoint or progress events) and not timers; says up front when a first call can be slow (a sleeping or cold STAR service) with the expected wait and why; shows elapsed time; keeps the client timeout above the real worst case; and on failure shows a clear error with a Retry. Each of these is a test assertion.

Step 6, keep surfaces in sync. If you add, change or remove any endpoint or tool: REST, gRPC and GraphQL, the npm SDKs (web4-api to web10-api; .d.ts, docs, tests), MCP tools, Postman collections, the STAR CLI if it wraps the endpoint, and the docs (Docs/Devs/API Documentation, the STARNET guides above, OASISDocsWebsite, OASISLearnWebsite) all change together.

Before each item: git fetch origin claims, read WORK-CLAIMS.md, claim it with a commit "claim: <item> [skip ci]" pushed to claims only. Never take an item claimed by someone else. Claude sessions own tracks 2, 3, 5, 6 and 7; GPT agents own tracks 4 and 9 and the OPORTAL roadmap (the OPORTAL agent also owns the OPORTAL hand-off targets that the store links to).

Rules:
- Work until every inventory row is done/total, with a passing CI browser run on the final commit. Do not stop to wait for CI or deploys; work on the next item meanwhile.
- Breadth first: every screen and action working end to end before any edge-case or hardening work.
- Real APIs and real clients only: no stubs, mocks or skipped tests. Never test against the shared Atlas cluster. Never make real payments (Stripe test mode only).
- Work on your own branch; push to Development at most every 30 minutes, as one batch. Docs go on Development and master. Update the work log and the MASTER_ROADMAP row in the same push as the work.
- Never put secrets, tokens, passwords or credentials in chat, source, logs or evidence; the smoke script reads credentials from the environment only. Any test credentials are created for the test and recorded only in seed or example-config files.
- Anything only David can give (accounts, keys, decisions, DNS): add it to Docs/WIP/Release and Status/ACTIONS-FOR-DAVID.md first (context, steps, reason, status and date, links; never secrets), then move on to the next item.
- Never use PowerShell. Clean up your own bin, obj, node_modules installed for tests, browser profiles, containers, throwaway avatars and worktrees. Report what was cleaned up.
- Report progress as done/total.
```

Notes for David (outside the prompts):
- Neither track exists in `MASTER_ROADMAP.md` yet; the prompts tell each agent to add its row.
- Prompt 1 touches the same page and branch as Sandy's uncommitted wait-feedback work and Mike's WEB6 catalogue repair; the prompt tells the new agent to coordinate through the claims branch.
- The WEB6 page lives in the Web6Site repo, and the older copy in `Oportal-DevPortal/sandbox` has drifted from it; the prompt asks for one source of truth.
