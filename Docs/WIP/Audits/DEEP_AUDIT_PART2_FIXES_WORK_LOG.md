# Deep audit part 2: fixes work log

Source: `OASISDocs/Audits/Deep-Audit-2026-12-23/REPORT-PART2.md`. Assigned: batches 1 (not finding 4), 2, 4 and 8 to 12 (74 findings).

## Progress: 45/74 findings fixed on draft PRs (none merged by this session)

The table below is the 23 December recount (36/74). The 9 counted since are described in the dated entries.

| Batch | Fixed | Left (report numbers) |
|---|---|---|
| 1 release blockers | 3/3 | |
| 2 no lost XP or items | 8/8 | |
| 4 SDK core and MCP | 9/11 | 52, 100 |
| 8 web apps | 3/16 | 22, 23, 59, 60, 61, 63, 66, 68, 69, 70, 71, 102, 104 |
| 9 Our World | 2/9 | 24, 25, 26, 27, 28, 74, 76 |
| 10 games and Hub | 1/5 | 30, 31, 32, 87 |
| 11 websites and sandboxes | 7/10 | 72, 73, 107 |
| 12 dead code | 3/12 | 46, 64, 77, 78, 79, 86, 97, 98, 112 |

## 23 December 2026

- Batches 1 and 2 written. They were pushed before compiling; a local compile and unit test run through the build slot is in progress. Private repos get no CI (GitHub Actions billing, already in ACTIONS-FOR-DAVID).
- Not covered by batch 2: queued use-item and quest progress are not yet kept on disk. Committed game libraries are old, so games need rebuilt libraries to get the fix.
- Our World Android: not compiled (no Unity build here).
- No offline-grant public key is shipped to games, because the matching server key is not confirmed (see ACTIONS-FOR-DAVID).
- Websites: Node tests pass locally; pages not viewed in a browser.
- The app restart zeroed `OPORTAL-JS/.git/config` and some freshly written files in this session's worktree. The config was rebuilt from the existing branches and the files restored from the pushed commit.
- Batch 4: SDK-1, 2, 3, 5, 6, 11 and 12 are on SDK draft PRs, Node tests passing locally (the WEB4 messaging test has not run). SDK-9 needs a published shared package, which this work may not publish. SDK-7 and SDK-4 wait for the MCP test run.
- SAND-7: dead developer-portal files deleted (OASIS#751). SDK-13: WEB4 types now cover every method (SDK#22) and the WEB6 README examples call real methods (WEB6 SDK PR); package weight and the other READMEs are still open.
- The app restart also zeroed a tracking ref in the Web6Site clone; repaired by fetching. The clone has uncommitted sandbox edits that are not ours, so SAND-3 and SAND-4 are waiting on their owner.
- Compiled and run locally: the WebAPI builds with OASIS#745; OGEngineClient tests pass (82, 2 skipped, both needing a live ONODE or the native DLL); WEB4 SDK npm test 35/35 and messaging 52/52. The Core idempotency tests did not run in the first pass and are queued again.
- OW-7: Our-World#23 (stacked on #20; #20 now has Dev merged in). Not compiled: no Unity, and Actions do not start on private repos. Production addresses answer 200. SITE-6: day-long image caching on the three website PRs.
- OW-10 (30 s timeout on every request; no shared helper or retry button yet) and OW-5 (shared picture cache, one rebuild after typing) added to Our-World#23. Not compiled. The UIManager and NFTFetchController sprite leaks in OW-5 remain.
- SITE-7 partly: old oasisweb4.com folder (OASIS#751) and the unused Founders image (OASISOmniverseSite#3) deleted. Other sites in the finding (OGEngineSite, trust, Web6Site, NFTMintFrontend) still open.
- OMNI-11: OASIS-Omniverse-Hub#9 (clan and inventory routes, circuit breaker, hidden tracker). Not compiled. The shipped config still points at localhost.
- OW-4 partly (portals, vitals HUD, tracker suppression) on Our-World#23; QuestHUDOverlay, SharedSeeds and UnifiedGeoDisplaySystem searches remain, so it is not counted as fixed.
- PORTAL-8: OPORTAL-JS unused files removed, push runs Chromium only (draft PR to dev).
- STARNET-4: STARNET#2 (tests and tsc pass locally). SAND-1: OASIS#752 runs the 19 engine tests in CI (115 cases pass); page-script tests and .vercelignore in Web4Site remain.
- SAND-5: Web4Site#3 (not run in a browser). SAND-3 and SAND-4 wait: the Web6Site clone has uncommitted edits to that page.
- OW-8 partly on Our-World#23: Native mode removed. Clients still call /star/ignite, because hotspot loading waits on the boot flag; that change needs a Unity run.
- PORTAL-3 and PORTAL-6 on OPORTAL-JS#15 (no "waking the service" elapsed-time message yet); PORTAL-5 partly (failed lookups no longer cached; still one request per person).
- STARNET-5: CI workflow added to STARNET#2 (the browser tests from the lumen branch are not merged). OCHAT-5 and OCHAT-6 partly: OChat branch fix/deep-audit-b8-ochat, tests queued.
- Count correction: of batch 8 today only PORTAL-6 is fully fixed; PORTAL-3, PORTAL-5 and STARNET-5 are partial and not counted.
- SDK-4 and SDK-7: MCP draft PR to OASIS-WEB6 main; server build and 14 tests pass. No installer checksum, because releases publish none.
- Core#63 idempotency tests pass locally (3/3), completing the local run the Tech Lead asked for.
- PORTAL-7 partly on OPORTAL-JS#15: developer modal thumbnails (11 MB to 0.7 MB) and a 20 MB upload limit; binary upload with a progress bar needs a server route and is open.
- OMNI-4 partly on OASIS-Omniverse-Hub#9: one game is preloaded by default. Open: per-game signal files, pause after preload, close before kill. Not compiled.
- OMNI-3 and OMNI-5 partly on OGEngineClient branch fix/deep-audit-b10-freeze: quest tracking saves in the background and the top-level quest text is cached; tests queued.
- SITE-7 mostly: unused files removed on draft PRs (OGEngineSite#2, trust#3, NFTMintFrontend#2; OASISOmniverseSite#3 and OASIS#751 earlier), and Web6Site has a main-into-Development PR. Open: Web6Site whitepaper-pdf.html.
- OCHAT-5 and OCHAT-6 (part): OChat draft PR to Development; 39 tests and the build pass locally.
- SAND-3 and SAND-4: Web6Site draft PR to main (not tried in a browser).
- OW-6 finding confirmed, note: the WEB4 add-karma route does not dedupe retries, so an idempotency key from the app alone would not stop a double award. It needs a server change first.
- OCHAT-2 and OCHAT-4 (part): WEB4 SDK draft PR stacked on #21; 53 messaging tests pass. No bulk key route yet; OCHAT-3 (IndexedDB) open.
- OCHAT-5: "Sign in again" button and sign-in progress added on OChat#3; 39 tests and build pass. Open: client id for new groups (server).
- SITE-7: Web6Site draft PR removes the unlinked whitepaper-pdf.html (close it if the page is used by hand).
- OCHAT-3 (part) on WEB4 SDK#23: saved history limited to 3,000 messages plus unsent; 54 messaging tests pass. Open: IndexedDB and row-by-row screen updates.
- Tech Lead request: OASIS#755 (draft) runs the health path tests for WEB6 and WEB8-10 in CI and adds curl to the STAR image; the WEB6-WEB10 Dockerfile paths were already correct.

## 2026-12-23 Founders site: paid mints refused (put ahead of the audit by the Tech Lead)

- Fix: NFTFoundersLandingPage#9 (to main, not merged; merging deploys the live site). The buyer's wallet is linked to their avatar before the mint; a refusal mints nothing and keeps the order retryable; orders now need an email before payment.
- Checks: `npm test` 208 pass with doubles. Not run against a live or deployed WEB4, and no live orders were read.
- WEB4 release that first required the recipient address to belong to the avatar: master 324415f082 (31 October 2026).
- Open: David's go-ahead to merge, then retry the stuck orders from the admin page.
- Later the same day: sales paused on the live site by the Tech Lead. PR 9 rebased onto it (212 tests pass, sales stay paused). PR 5 (the same fix) merged into dev for a Devnet mint test, which has not run: the dev site still reports mintOpen false.
- OW-9 on Our-World#23: each model load has its own result, returns only a finished model (otherwise the picture), templates stay hidden, caches keyed by content or address. Not compiled or run (no Unity); no test added for the same reason.
- STARNET-3 part: STARNET#3 removes ARCHIVE (375 unreferenced files). The unreachable src files and unused packages wait for work/lumen-track11 to merge. Not counted as fixed.
- OMNI-12 part: OASIS#765 (draft) removes the unused NativeWrapper (example not compiled). Other committed game libraries need versioned downloads first. Not counted as fixed.
- Tech Lead request: STARNET#4 (draft) tells non-Wizard accounts up front that minting needs a Wizard and removes an unused method that posted to a missing route. 11 tests and type check pass; not viewed in a browser. Conflicts with work/lumen-track11 in NFTMintingPage.tsx.
- HOLO-25 part: OASIS-Holochain-hApp draft PR removes three coordinator files that are not compiled (not built here). The NLog recursion fix is written with tests and waiting for a build. Not counted as fixed.
- Tech Lead request (token sends): drafts oasisweb4.com#4, OASISLearnWebsite#5, STARNET#5 and OASIS-API-Javascipt-Package-WEB4#25; Wallet-API.md updated. STARNET's wallet page Send button still posts placeholder values to a route that does not exist (as do its other /Wallets/ calls); left for work/lumen-track11.
- OW-11 part: Our-World draft PR removes 473 exact duplicate files under lfs/objects (no checkout, Unity not opened). Build output, .gitignore and unused packs remain.
- Batch 10 freeze: OGEngineClient#19 (draft) queues tracker saves and reads quest text from the cache. 84 client tests pass, 2 skipped; native build and games not run.
- HOLO-25 part: NextGenSoftware-Libraries draft PR fixes the NLog colour-log recursion, with unit, integration and harness projects, all passing.
- Tech Lead request (Founders tiers): NFTFoundersLandingPage#11 (draft to dev, not merged) spells out the monthly Solana NFT mint allowance on the tier cards and FAQ. Must not go live until the limit is built. 263 tests pass; checked in a desktop browser only.
- Tech Lead check (Founders double mint): a retry after a 400 was not ruled out, so NFTFoundersLandingPage#9 now treats only 401, 403, 429 and request validation as a refusal. 220 tests pass. Whether the Founders mint account is a Wizard is not verified (on David's list).
- Tech Lead request: NFTFoundersLandingPage#12 (to dev, not merged by me) puts the narrowed mint refusal on dev for David's test order. 271 tests pass.
- Tech Lead request (bigger Founders limits): NFTFoundersLandingPage#11 (draft) now says 1,000 / 250 / 50 compressed mints a month, with normal NFTs limited to 22 / 11 / 7. Goes live only with compressed minting and the limits.

## 2026-12-23: prices, credits, historical notes, Discord links
- Plan fees shown in pounds: oasisweb4.com#5, Web6Site#9 (held, not merged). #5 also removes the dead Buy credits section and fixes the pricing page on phones.
- Retired-site and historical-proposal notes: oasisweb4site#1, NFTMintFrontend#3, oasisweb4#1.
- Discord links now q9gMKU6: OASIS docs pushed to Development and master; PRs OASIS#776, STARNET#6, STAR-ODK#57, OASISDocsWebsite#6, OASISLearnWebsite#6, Our-World#25, oasisweb4.com#6, OASIS-API-Unity-Package#2, NFTFoundersLandingPage#13 and #15.
- Open: merges, live-site check, compressed option coming soon (both mint screens), STARNET#4 rewording.
- PORTAL-8 is on OPORTAL-JS#16 (progress 38/74). NFTFoundersLandingPage#9: test script fixed for the CI runner (824b3ab4). Many private-repo checks did not start: GITHUB-ACTIONS-BILLING.
- NFTMintFrontend#4: compressed option shows coming soon; 58 tests, checked at three sizes; merging deploys no site. STARNET#4: paid-plan wording, 11 tests. NextGenSoftware-Libraries#5: MetaDataHelper.cs (all commented) deleted, not built since. All unmerged.
- SAND-2: FAHRN Solve fixed on OASIS#751 and Web6Site#10 (SDK README was already fixed). HOLO-22 part: holochain-client-csharp draft PR deletes 31.9 MB of unused files; template copies and history remain.
- PORTAL-4/5: OPORTAL-JS#17, WEB4 SDK#26, WEB5 SDK#5 (drafts). WEB4 and STAR count, paging and names routes written with tests, not compiled yet (build queue). OCHAT-1: OPORTAL-JS#18 and STARNET#7. STARNET-1 part: STARNET#8, stacked on work/lumen-track11 (which holds the STARNET-2 fix, finding 63).
- STARNET-1: WEB5 `GET /api/store/summary` (21 catalogues) written with tests, committed locally, not compiled. SDK (WEB5 SDK#5), MCP catalogue (OASIS-WEB6#79), Postman and docs updated. STARNET#8 reads it on the store home (231 tests pass; viewed at three sizes in demo mode only). Merge only after the route is deployed.
- PORTAL-3: OPORTAL-JS#19 (stacked on #15) adds the "waking the service" elapsed-time message. Still open: the long limit covers only the listed read routes, and there is no retry button.
- Batch 8 still open or part: PORTAL-1 (popups still loaded up front), PORTAL-7 (binary upload route), OCHAT-2 (bulk key route), OCHAT-6 and STARNET-5 (parts).
- SAND-1: still open in Web4Site. Against the current engine its page tests fail widely (cql-ask 63 of 73, cql-playground 16 of 67, sandbox-api 4 of 14), and two engine cases in cql-text are out of date (LIKE patterns are now supported). Needs the sandbox owner; no CI added.
- SDK commit pins to switch to published versions at release: OPORTAL-JS#18 web4-api af202b9842ec5d0878e4530b52935d16ff73f1f7; STARNET#7 web4-api a1b80cd7d82d47bb968e9a057b7849e1e49b9bb1.
- Not started: batch 9 (Our World, needs Unity) and the rest of batches 4, 10, 11 and 12.

## 24 December 2026: STARNET store review follow-ups

- STARNET#9 (review S1-S3, R1, R2) cleared on code by the reviewer; head 20194a0c, 244 tests. Not viewed in a browser.
- Package store (review B1 follow-up), committed locally and **not compiled or run**: a package is recorded against the store that accepted it; publish fails when no store takes it; older records naming IPFS are read from the other stores. Tests cover fail-over, refusal and old records at upload level, not a whole publish.
- Release checklist: on the released STAR, publish an item, find it in the store, download it, unpublish it.
- Also local and waiting for a build slot: unpublish flag (B2), GeoNFT decimals (S4), list paging and names, store summary.
- Batch 8 still open: PORTAL-1 (popups on demand), PORTAL-7 and OCHAT-2 (need server routes), OCHAT-6 and STARNET-5 (parts).

## 24 December 2026: more findings

- Progress: about 43/74 on draft PRs (last full recount was 36 on 23 December; not recounted line by line since).
- SITE-2: OASISOmniverseSite#4. SITE-3 and SITE-4: oasisweb4.com#7. Neither viewed in a browser; the redirect needs a Vercel preview.
- PORTAL-1 (part): OPORTAL-JS#20 fetches popups on first open; all opened once locally with stubbed data. Bundling, defer and the background GIF remain.
- PORTAL-7 and OCHAT-2 (part): multipart file routes and a bulk device-key lookup, committed locally and **not compiled**. The portal, the engine and the SDKs do not call them yet.
- OCHAT-6 (part): OChat#3 now runs CI on pull requests to Development, builds native apps only when they change, and keeps browser tests in tests/e2e.
- Portal upload limit lowered to 10 MB (OPORTAL-JS#15 branch): a larger file cannot be stored as one record.
- Batch 4: SDK-1, 2, 3, 5, 6, 11, 12 already have draft PRs.
- STARNET-5 rest waits for the work/lumen-track11 merge and a published SDK.
- Still open and not waiting on anyone: OMNI-13, SAND-6, OW-12, HOLO-24, SAND-1, and wiring the new routes into the portal, engine and SDKs.

## 24 December 2026: full recount, 38/74

- Strict count of findings fully fixed on a draft PR: **38/74**. The earlier "about 43" counted part fixes and was too high.
- SAND-1 fixed: Web4Site#4 (page tests pass locally, CI workflow, `.vercelignore`) and OASIS#752 (the engine's own tests). Merge OASIS#752 with Web4Site#4.
- OW-12 part: Our-World#26 (WRLD resources removed, impact sprite imported at 2048). The sample scene stays: `MainMenuManager` loads it. Not built.
- OMNI-13 part, written and not compiled: one reader for the teleport arrive file (the old one read `targetMap`; the Hub writes `map`). The audit was wrong that nothing calls it.
- HOLO-24, written and not compiled: Blazor and WinForms templates on .NET 10 and the NuGet client, with CI; the others out of the solutions.
- MCP catalogue (OASIS-WEB6#79) and WEB4 SDK (SDK#26) have the device-key lookup and file routes; Postman updated in the local OASIS commit.

| Left (report numbers) | Waits on |
|---|---|
| 23, 60, 61 | Queued .NET builds, then PR and review |
| 87, 97 | Queued builds; 87 also needs game builds in CI for the rest |
| 68, 102 | Queued build, then wiring the portal and engine |
| 22, 59, 69, 70, 71, 104 | Nobody: not finished |
| 63, 66 | Merge of work/lumen-track11 (66 also a published SDK) |
| 52 | Publishing a shared package |
| 100 | Nobody: not finished |
| 24, 25, 26, 27, 28, 74, 76 | Unity builds in CI; 28 also a server change |
| 30, 31, 32 | Game client and Hub builds |
| 46, 64, 77, 79, 86, 98, 112 | Nobody, except 64 (lumen merge) and 86 (versioned library downloads) |
| 78 | A Unity build report |
| 107 | The sandbox branch `work/sandbox-web4` |

## 2026-12-24: the findings that waited on nothing

Progress: 43/74 findings fixed in full on a draft PR. CI results for these drafts have not been checked.

- Fixed in full: OCHAT-3, OCHAT-4, OCHAT-6 (WEB4 SDK and OChat drafts; the storage change is with the reviewer), PORTAL-1, PORTAL-3 (OPORTAL draft; all portal check scripts pass locally).
- Fixed in part: OCHAT-5 (token renewal before the first lookup not verified); SDK-13 (one module can be imported alone and README counts are tested; MCP README tool count not checked); SITE-5 (providers page only: OASIS#785, OASISOmniverseSite#5); HOLO-22 (holochain-client-csharp#11; conductors are not yet downloaded at build time); OW-13 (Our-World#27 removes 49 unused scripts; no new tests); OW-2, OW-3, OW-4, OW-5, OW-10 (Our-World#28, not compiled); OMNI-3 and OMNI-5 (OGEngineClient tracker and quest text); OMNI-4 (Hub preloads one game and pauses it; files are not yet split by game).
- Waiting in the build queue, not pushed: HOLO-24, HOLO-25 (NLog recursion), OMNI-13, and the .NET batch.
- Not done: OW-8, and the server side of OW-3 and OW-6.
- Found: Our-World's .gitignore ignores *.meta, so many script metas are not in git and a fresh clone may lose scene references. Not verified.
- Leftover to remove by hand: empty folders under C:\c, made by a mistyped path.

## 2026-12-24 - SDK sign-in review fixes, publishing hold (Claude)
- Reviewer blockers on the WEB4 messaging branch fixed (one shared renewal, sign-out never undone, no retry as another avatar): SDK `4ba2c8085bbf565190f3c2c95265fb221fcc6cf9` (messaging 64/0, npm 34/0), cleared by the reviewer on code subject to the last two fixes as written.
- SDK commit pin to switch to the published version at release: OChat (`c7d1f9e0c04e`) pins `4ba2c808`.
- Nothing merges to main in the WEB4 SDK and no SDK is published until David says yes (NPM-SDK-PUBLISH in ACTIONS-FOR-DAVID).
- Still waiting in the local build queue (not compiled or run): paging/names routes, unpublish flag and package store tests, HOLO-24 templates, OMNI-13 test, HOLO-25.

## 2026-12-24 - Device-key lock and Our World scene searches (Claude)
- Messaging: tabs opened together now create one device key (WEB4 SDK#27, draft, stacked on #23; messaging 65/0, npm 34/0). The reviewer-cleared commit is unchanged.
- OW-4: remaining per-frame scene searches shared and limited to four a second (Our-World#28, `9d1db6ff`). Not compiled or run; no play-mode test, so it is not counted as fixed.
- Uncompiled HOLO-24, HOLO-25 and OMNI-13 work is committed locally; the .NET batch was already. All wait for a build slot.
- Strict count unchanged: **43/74** findings fixed in full on a draft PR. CI results not checked.

## 2026-12-24 - Hub signals per game (Claude)
- OMNI-4: arrivals name their game, games behind the one played are paused by their own signal, games are asked to close before being killed, and the last played game is preloaded. Committed locally (Hub, OGEngineClient branch `fix/deep-audit-b10-hub-signals`, protocol doc with the OASIS .NET batch). Tests are queued for a build slot; not compiled, not pushed, not counted.
- Still open: OW-8; OW-3 and OW-6 need server work (the STAR nearby route returns only id and name after loading every GeoNFT, and WEB4 has no nearby route).
- Strict count: **43/74** on draft PRs.

## 2026-12-24 - Group resend and MCP docs (Claude)
- OCHAT-5: a resent group create (same Idempotency-Key, which the SDK already sends) returns the group it made. Committed locally with a test (Core and OASIS), queued for a build slot. Token renewal before lookups is covered by the SDK's renew-and-retry on 401 (code reading).
- SDK-13: MCP READMEs no longer say passthrough is omitted; package text says 531 tools (OASIS-WEB6, branch `fix/deep-audit-b4-mcp-ids`). ES module build and smaller tool sets remain.
- Paging/names test build found a wrong type in the new test; fixed locally, queued again.

## 2026-12-24 - Our World picture leaks (Claude)
- OW-5: the remaining sprite leaks (quest artwork, quest popup, Fetch popups, GeoNFT detail) now share one sprite per address through the image cache, which frees unused ones (Our-World#28, `7d93cd47`). Not compiled or run; not counted.

## 2026-12-24 - HoloNET templates (Claude)
- HOLO-24: Blazor and WinForms templates on .NET 10 and the NuGet client build locally with 0 errors (not run); draft PR to holochain-client-csharp `Development` with a CI build. Progress: **44/74** findings fixed on draft PRs.

## 2026-12-24 - Unbuilt work pushed as drafts (Claude)
- Local builds are paused, so queued builds were stopped and the work pushed **not compiled or run**: OASIS#800, OASIS-API-Core#81, OASIS-ONODE-Core#38, STAR-ODK#60, OGEngineClient#20 (stacked on #19); updates to OGEngineClient#19, Hub#9 and OASIS-WEB6#79.
- Sent to the reviewer: paging/names/device keys, STARNET unpublish and package store, GeoNFT decimals.
- Open: check CI on all of these; ONODE.Core tests run in CI only (firewall hold). Progress stays **44/74** until CI passes on these.
- Merge order: submodule PRs first, then OASIS#800 (its Railway pins point at the submodule branch commits).

## 2026-12-24 - Review of OASIS#800, STAR-ODK#60, Core#81, ONODE-Core#38 (Claude)
- 2 blockers and 8 should-fix items. Fixes pushed, **not compiled or run**: OASIS `655389d5`, STAR-ODK `4b4749f4`, Core `4686dcb1`, ONODE-Core `0c4c8115`.
- Behaviour change: the four `get-all-avatar-names` routes are now Wizard-only; bulk names show only usernames shared with the caller.
- Open: paging/counts still load the whole list (S2); names still load one avatar at a time (S3); re-review and CI pending; WEB6 and OGEngineClient pins need a reviewer. Progress **44/74**.

## 2026-12-24 - Second and third reviews, reward delivery, Founders wording (Claude)
- OASIS#800 no longer pins OGEngineClient. Password and email-change routes are out of MCP; the MCP location search and the GeoNFT near-me search take decimal degrees and metres.
- Reward delivery: OGEngineClient#19 (per-avatar waiting items, request limit) and OASIS#801 (one Idempotency-Key is one reward; a failed save answers 503; one reward at a time per avatar, held by a temporary claim holon). Route tests run two requests at once on SQLite. **Not compiled or run**: one compile is queued. Do not pin #19 until #801 is merged.
- #801 needs `OASIS.Security.RecordIdKey` in the DNA (map visits already need it).
- Founders draft PR 11: monthly allowances now say compressed NFTs only (1,000 / 250 / 50). No OPORTAL or price page draft with the old wording was found in open PRs or pushed branches.
- Open: CI and the reviewer's re-check; HyperDrive-Client, the Learn avatar tutorial and two MCP tools still name the now Wizard-only `get-all-avatar-names` route. Progress **44/74**.
- Cleanup: earlier build outputs and temporary worktrees removed (about 7.7 GB); branches kept.

## 2026-12-24 - Ledger format and Genesis wording (Claude)
- Review T5: the inventory operation ledger is saved again as an object of operation id to item id (limit 200), which the MongoDB provider reads. Tests added in the MongoDB provider unit tests. OASIS#801 `ac9a34c4d1`, Core `8b5c22db`. **Not compiled or run**.
- Founders draft PR 11: Genesis reads as Gold features for life with 750 compressed mints a month in total, 3 million API requests, $1 AI and 10 GB, differing from paid Gold. OPORTAL and price page wording is drafted in the shared notes only; no draft branch exists for those pages.

## 2026-12-24 - Prices and limits sweep; review T6, T7 (Claude)
- OASIS#801: the reward claim is released only by its holder, and a missing RecordIdKey answers 503. Not compiled or run.
- Corrections true today (pounds, storage marked planned, AI allowances): oasisweb4.com#5, new drafts on STAR-ODK and OASIS, oasisweb4#1. Web6Site#9 already covered Web6.
- New limits and Founders wording (live only with the feature): oasisweb4.com and OASIS stacked drafts, Founders#11.
- No change needed: OPORTAL-JS (amounts come from the API), docs and Learn websites, SDK repo (no matches in the search), STARNET ARCHIVE (STARNET#3 removes it), oasisweb4site (retired).
- Nothing published.

## 2026-12-24 - Review T8 (Claude)
- OASIS#801 `00704560c6`, Core `7c1ce737`: an item already held answers 409 (the game stops resending) and a failed load or save answers 503, with route tests. **Not compiled or run**.

## 24 December 2026: price wording follow-up (Claude)

- oasisweb4.com PR 5 and Web6Site PR 9 are merged. The "(planned)" storage commit had missed PR 5, so it is re-raised as draft oasisweb4.com PR 9; draft PR 8 (mint limits) is rebased onto it.
- Read through: WEB6 Partner Overview, the npm and SDK READMEs. Postman collections were filtered for plan, price, limit, storage and mint wording (no figures found). Nothing published.
- Partner Overview daily call limits were wrong (20/100/500/2,000); corrected to 1,000/10,000/100,000/1,000,000 in draft OASIS PR 804. Python SDK README was already right.
- Still open: CI result on the price drafts; OASIS 801 compile (queued).

- 24 December: review follow-up E1. An offline inventory grant or GeoNFT collection that could not be stored was rejected for good; it is now retried (draft OASIS PR 805, with its Core change). Not yet compiled or run. OASIS 801 is cleared by review once CI passes; merge 800, then 801.

- 24 December: review of PR 805 found the retry could hold up the shared command queue. Now ordered per avatar, given up after about a day, a missing avatar record refused at once, and other load faults retried. Sent back for review; not yet compiled or run.

- 24 December: review fixes E4 and E5 pushed to PR 805 (missing GeoNFT refused at once, queue ordering no longer reads payloads), with ONODE-Core PR 39. Merge order: 800, 801, 805 once CI passes. OASIS 804 cleared by review.

- 24 December: PR 805 cleared by review once CI passes, with its status code changed to 422 (e195d54705). Follow-up pushed as a draft: a holon is reported missing only when every provider asked says so. Not yet compiled or run.

- 24 December: review of PR 810 changed the rule: the first provider asked decides whether a record is missing. Reworked and pushed; not yet compiled or run.

- 24 December: surfaces left behind by the Wizard-only name routes. Learn avatar tutorial now uses the directory search (OASISLearnWebsite#7, draft). HyperDrive client search changed the same way; its tests are running, not yet pushed. The two MCP tools already require a Wizard: no change needed.

- 24 December: PORTAL-7, the portal now uploads files as multipart (OPORTAL-JS draft, fix/multipart-upload). Merge only after OASIS#800 is deployed. Browser test updated, not run. No percentage progress bar (spinner only).

- 24 December: OCHAT-2, WEB4 messaging now fetches recipients' keys in one bulk call (draft, fix/messaging-key-lookup; 66/66 messaging tests). Merge only after OASIS#800 is deployed. OChat picks it up when its SDK pin moves.

**2026-12-24, local verification on this PC.** Compile: WEB4, STAR and HyperDrive test projects built; MongoDB inventory ledger tests 3/3. Reward route tests failed 7 of 12: the SQLite provider shared one DbContext across concurrent calls (OASIS#822, draft, not built) and the tests relied on another test configuring the shared provider manager (fixed on OASIS#801). Two compile faults in new tests fixed (OASIS#800, OGEngineClient#19, not rebuilt). The C# compiler now crashes on this PC, so CI is the only verification. Hold OASIS#801, 805, 810 until 822 is in and the reward tests pass.

**2026-12-24, WEB4 SDK surface gaps (Tech Lead job, outside the 74 findings).** Ten routes added on SDK draft PR 30 (npm test 28 pass, 1 skipped); none is live in production in this form, so all ten wait for a deploy. Draft OASIS#826 pins that commit and keeps the three password and email-change routes out of MCP. Nothing published or merged.

**2026-12-24, HyperDrive manager manifest (Tech Lead job).** Draft OASIS#833 stacked on #831: 22 rows added, 2 changed signatures replaced, 4 methods held for a decision, so the check stays red until then. #831 covers the ledger link and the three projects missing from solutions. The PowerShell verifier has not run.

**2026-12-24, manager methods (Tech Lead follow-up).** Draft OASIS-API-Core#90: caller responsibilities documented on three manager methods; the stored-avatar read is internal, visible to ONODE.Core. Not compiled. The three documented methods are not yet in the OASIS#833 manifest (waiting for the Tech Lead).

**2026-12-24, manager method review.** Route check and SeedsManager check done; record is in private OASISDocs (Security). Manifest rows for the three documented methods still wait for the Tech Lead. OASIS-API-Core#90 still needs a CI build with ONODE Core.

**2026-12-24, manifest rows added.** OASIS#833 (aea4eff64a) lists the remaining methods and pins OASIS-API-Core#90. CI and a hand-started API build (run 51651840716) are pending; review of the private route record requested.

**2026-12-24, portal account forms.** Draft Oportal-Old#1 and oasisweb4.com#10: ask for the current password when changing password or email. 17 browser tests pass locally against a stand-in API; not yet tested against the new API build. OPORTAL profile page waits for the API to accept the field.

**2026-12-24, portal account forms (continued).** Draft OPORTAL-JS#22: current password asked when changing email, both profile screens, 10 browser tests and 11 script tests pass locally. Oportal-Old#1 and oasisweb4.com#10 also send the password confirmation and note the sign-in after an email change (17 tests pass). Old portal is still served on a Vercel address. Not tested against the new API build.

**2026-12-24, OCHAT-5 finished.** A test with the real SDK client shows an expired sign-in is renewed during the first name lookup (OChat `fix/deep-audit-b8-ochat`, 41 unit tests pass locally). Progress: **45/74**. Also opened NFTFoundersLandingPage#17 (draft, one log line; merging deploys the shop, so it waits for David).

**2026-12-24, portal account forms, username and email code.** OPORTAL-JS#22, oasisweb4.com#10 and Oportal-Old#1 now ask for the current password on a username change too, and show a confirmation-code step only when the API reports an email change as pending. Pushed **untested** (marked in each PR); the three browser suites are queued in the build slot.

**2026-12-24, portal account forms tested.** The three browser suites pass locally against stand-in APIs: OPORTAL 20, oasisweb4.com 12, old portal 15. The untested notes are off the PRs. Still not tried against the new API build; nothing merged.

**2026-12-24, sign in again after the email code.** oasisweb4.com#10 and Oportal-Old#1 now reload the portal and open its sign-in panel with a message (16 and 13 browser tests pass locally). Note: `avatar/sign-in.html` on oasisweb4.com saves only `oasis_jwt`, not the key the portal reads, so signing in there does not sign in to the portal; to be fixed.

**2026-12-24, sign-in page fixed.** oasisweb4.com#10 now keeps the sign-in from `avatar/sign-in.html` where the portal reads it; 14 browser tests pass locally.

**2026-12-24, sign in again after a password change.** Oportal-Old#1 and oasisweb4.com#10 warn before saving, then open sign-in with "Password changed. Please sign in again."; password and email cannot change in one save. OPORTAL has no signed-in password change. Not run locally (runs paused); GitHub browser tests pending.

**2026-12-25, dashboard follow-ups.** Removed an unused `createWallet` method that posted to the wrong route (drafts OASISPortalDashboard#1, Oportal-Old#2). Browser tests on the account drafts had not run in CI: `ubuntu-latest` moved to 26.04, which this Playwright does not support; pinned to 24.04, results pending. The Vercel preview on Oportal-Old#1 fails on every commit, cause not read (no access to that Vercel team).

## 25 December: the 29 findings not yet counted as fixed (45/74 fixed)

Replaces the 24 December "Left" table. Numbers are report numbers.

| Findings | State | What it needs |
|---|---|---|
| 23, 60, 61, 68, 102 | Code on drafts (portal, STARNET and SDK sides wired) | The server routes in OASIS#800 proven in CI and merged; 102 also has no upload progress bar |
| 87 | One part of OMNI-13 written, not compiled | A build, then game builds in CI for the rest |
| 24, 25, 26, 27, 28, 74, 76 | Some parts on Our-World drafts, not compiled | Unity builds in CI; 28 also a server change |
| 30, 31, 32 | Parts on OGEngineClient and Hub drafts | Game client and Hub builds |
| 63, 66 | Fix is on another branch | Merge of work/lumen-track11; 66 also a published SDK |
| 52 | Not done | Publishing a shared package (outside this work) |
| 100 | Part done (types, README counts) | An ES module build and smaller tool sets |
| 46, 77, 79, 98, 112 | Part done on drafts | Larger clean-ups not yet written: conductor download at build time, unused Unity packs, ORM duplication, shared site header and footer |
| 86 | Part done (OASIS#765) | Versioned library downloads |
| 64 | Part done (STARNET#3) | Merge of work/lumen-track11 |
| 78 | Not done | A Unity build report |
| 107 | Not done | Merge of the holochain-client-csharp sandbox branch |

**2026-12-25 12:26 UTC.** Browser tests pass on GitHub for oasisweb4.com#10, including the password-change message. Oportal-Old#1 is still queued after an hour. OPORTAL-JS#22 shows no browser test run (private repo; Actions billing).

**2026-12-25 14:26 UTC.** Browser tests now pass on GitHub for Oportal-Old#1 too, including the password-change message. Its Vercel preview still fails (cause not read).

**2026-12-28 00:50 UTC.** PR 831 is merged. Brought `Development` into 802 (b0e8825eac) and 804 (d77a20bb4f); CI results pending. 833 (retarget to Development) and 805 (based on the reward branch) conflict on submodule pins and are still to do.

**2026-12-28 01:25 UTC.** 802 failed on a stale DNA key index; regenerated and pushed (05e833af83). 833 waits for OASIS-API-Core#90 to merge (merge order 831, Core#90, 833), then retargets to Development. 805 stays on the reward branch: its submodule conflicts need a build to verify.

**2026-12-28, 805 and 804.** 804 is green (d77a20bb4f). 805 has Development merged in (6227f408e7); build and tests running on tmp/atlas-805-tests (delete that branch afterwards). Core#90 has no checks because of Actions billing and awaits review and merge.

**2026-12-28, Tech Lead follow-ups.** 804 docs are on master (a873fdec11); no old limit figures found elsewhere. Core#90 has Core Development merged in (3a47461aed); 833 is retargeted to Development with that pin (adf1b51ed7), building on tmp/atlas-833-tests, which also regenerates the method manifest (commit its artifact, then delete the branch). PRs for 805: Core#101, STAR-ODK#69, WEB6#84. 805 run queued; 802 still running.

**2026-12-28 06:15 UTC, 805.** On hold. SQLite concurrency fault handed to the HyperDrive session (tests stay failing until fixed). ClanManager DNA fix is Core e22402d4ca, separate from c23ee13f8a. #801 is not in Development or live. 833 and Core#90 wait for 842 and 738.

**2026-12-28 06:51 UTC, reward claim on its own.** Branch work/reward-claim (parent and OASIS-API-Core) carries the #801 claim fix from Development without the paging work (#800): all commits applied, only the Core pin differed. Added a logged error for a missing RecordIdKey and MongoDB replica-set tests. Running on tmp/atlas-claim-tests, with a SQLite baseline on Development. Only WEB4 runs the claim code.

**2026-12-28 16:10 UTC.** Reward claim on MongoDB: 5 of 6 passed; fixed the sixth (a contended claim write now waits instead of failing) and re-running with 805. WEB4 address setting: draft PRs in the six component libraries (not built or tested); 13 groups left.

**2026-12-28 16:31 UTC.** One WEB4 address setting: 15 of 19 interface groups have draft PRs (not built or run). Left: three old portals awaiting a fix-or-retire decision, and Metabricks on its own branch.

**2026-12-28 20:45 UTC, PR states.** Still 45/74 findings fixed on PRs; not recounted finding by finding against merges. Of the 86 PRs this log names: 10 merged, 19 drafts and 1 open PR green and mergeable (NFTFoundersLandingPage#12); the rest are failing, conflicting, without checks or with mergeability not yet computed. Green drafts: NextGenSoftware-Libraries#5, OASISOmniverseSite#3/4/5, OGEngineSite#2, trust#3, Web4Site#3/4, Web6Site#10, holochain-client-csharp#11, STARNET#3/4/5/7, OPORTAL-JS#22, WEB4 SDK#23/27, NFTFoundersLandingPage#11/13. Left as drafts: several deploy a site on merge or depend on unmerged server work, and STARNET main, the WEB4 SDK main and Founders 9-13 are on hold. Many private-repo failures are the Actions billing block; not each one was read.

**2026-12-28, later.** Secret-scan drafts: 8 of 9 green; Metabricks#1 failed on a submodule entry with no address (`bloom`), removed in 43496c6033, CI not yet read. OASIS#890 build and scan checks pass. OPORTAL-JS#22 checks did not start (Actions billing). Account screens: oasisweb4.com#10 and Oportal-Old#1 browser tests pass; Oportal-Old's Vercel preview still fails. MetaBricks plan updated in ACTIONS-FOR-DAVID. #802's Solution Integrity check now fails only because its branch is behind Development on three submodule pins. My temporary test branches are deleted. Still 45/74.

**2026-12-28, finding 100 (SDK-13).** The MCP proxy now takes `OASIS_MCP_LAYERS` (for example `web4,web6`) and lists only those layers; unit tests and both READMEs updated (OASIS-WEB6#75, 3fd99889bb). Not compiled or run: private-repo Actions are blocked by billing. Still open for 100: the SDK ES module build. Progress unchanged at 45/74 until CI is green.
