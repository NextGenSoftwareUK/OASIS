# OCHAIN work log (track 13, Olly (Claude))

Design: [OCHAIN_DESIGN.md](../../Devs/OCHAIN_DESIGN.md). Branch: `work/ochain` in the OASIS repo and in the Core submodule.

## Progress

| Item | Done/total |
|---|---|
| Stages complete and green in CI | 0/2 |
| Design points settled | 6/6 |
| Stage 1 parts written and compiled (stamp, subtree roots and verify, proofs, replica repair, CQL proofs, API surfaces) | 6/6 |
| Stage 1 parts green in CI | 0/6 |
| Tech Lead's review gaps closed in the design and the code (threat model, healing, deletion, hourly lookup) | 4/4 |
| Stage 2 parts written and compiled (batches, chain writers, schedule, API surfaces) | 4/4 |
| Stage 2 parts green in CI | 0/4 |
| "Verify this holon" screens written, checked with a stubbed answer only (WEB4 sandbox, OPORTAL) | 2/2 |
| "Verify this holon" screens proven against the real backend | 0/2 |

## Open items

- Not yet compiled: the new WEB6 MCP tools, which need WEB6 to WEB10 checked out together. Not yet run: the integration tests, MongoDB and the chain anchoring, which run in CI.
- The two screens wait for a deployed OCHAIN API: signed-in Playwright runs, Firefox and WebKit, and the review gallery. The WEB4 sandbox has no Playwright spec for its tab yet, because that setup is on `work/sandy-sandbox-visual-gates`.
- Save cost on SQLite: no extra SQL command on an insert or an update. The time difference is below the noise of the PC and CI runs so far, so no millisecond figure is claimed. MongoDB timings come from CI.
- Overlap with open pull requests, one or a few lines each: `MongoDBOASIS.Activation.cs` (PRs 727 and 730), `HolonRepository.Part2.cs`, `HolonRepository.Import.cs` and `MongoNativeRecordWriter.cs` (PR 727).
- The secret scans on the private repos' pull requests cannot start until the GitHub billing item in ACTIONS-FOR-DAVID (`GITHUB-ACTIONS-BILLING-WEB6-2026-12-06`) is resolved.
- PocketBase and ScyllaDB delete with a native flag and do not store a new stamp with it, so a deletion they made is reported as a mismatch.
- SQLite's own soft-delete branch does not stamp. Nothing calls it: the provider always deletes for good there, and Core's soft delete is an ordinary save.
- The live Railway DNA has no `OASIS.OChain` section. The defaults (off) apply until it is added.

- Anchoring works from MongoDB or SQLite as the primary store. With any other primary the job stops and says so.
- The legacy `EthereumOASIS` and `ArbitrumOASIS` classes cannot anchor. The `Web3Core` versions can.

## Entries

- **23 December 2026.** Took over the track. Settled the six design points and revised the design. Two changes from the 16 December version: a save writes only its own stamp and never its ancestors, and the hash leaves out version numbers and dates because many providers reassign them after Core has prepared the save.
- **23 December 2026.** Pushed the stamp, verification, proofs, replica repair, DNA settings, harness and CI workflow (`bb0aad9bf1`). Its CI run was still queued when last checked, so nothing was confirmed.
- **23 December 2026.** Closed the Tech Lead's four gaps. A table says what each layer detects. Deletes are stamped, by Core or by the provider that marks the record. A lost stamp is `Suspect`. Replicas that differ are a `Conflict` and are never healed. The hourly lookup has a partial MongoDB index, with a test that reads the query plan. Added the endpoints, gRPC, GraphQL, Postman, npm SDK (29 of 29 tests pass, with the coverage test pointed at these controllers), 2 MCP tools, STAR CLI commands and docs. The API surface check reports no gaps. The C# is not compiled yet.
- **23 December 2026.** Found by reading: MongoDB, Neo4j and SQLite archives refuse to return more than 32 MB or 1,000 versions, and OCHAIN asked for 64 MB, so every history check would have failed. It now asks for 32 MB and the newest 1,000 versions, and says so when a history is longer.
- **23 December 2026.** Wrote stage 2. Each finished hour's stamps become one root on each configured test chain. The anchor record is its own claim, so there is no separate claim holon. Added 4 endpoints and `includeAnchors` to REST, gRPC, GraphQL, Postman, the npm SDK (29 of 29 tests pass), 4 MCP tools, the STAR CLI and the docs. CI gets a second job that anchors to a local EVM chain and a local Solana validator. Also found and fixed: a node only registered providers in its replication and failover lists, so an anchor chain would never have been found. The C# is not compiled yet.
- **23 December 2026.** Wrote the two "Verify a Holon" screens: a tab in the WEB4 sandbox ([draft PR](https://github.com/NextGenSoftwareUK/Web4Site/pull/2)) and an OPORTAL popup ([draft PR](https://github.com/NextGenSoftwareUK/OPORTAL-JS/pull/14)). Both use the same file to put a result into words. With a stubbed answer, both were checked in Chromium at desktop, tablet and phone sizes: no axe violations, no layout faults in OPORTAL and no sideways scrolling in the sandbox. Tests: 7 of 7 for the shared file, and 3 of 3 for the OPORTAL case that needs no sign-in. They stay unmerged until the API is deployed.
- **23 December 2026.** Found by reading: a holon with versions from before OCHAIN was on came back as `Verified`, although those versions cannot be checked. It is now `Partial`, as the API docs say, and the unit test that expected `Verified` is corrected. Not compiled yet.
- **23 December 2026.** Read the save path, provider edits, API controller and anchor service by hand and found no new faults. Added an integration test that two replicas still hold the same stamp after a soft delete. The conditional delete path is checked by reading only: the primary stamps it once and the stored record is copied. Still waiting for a local build slot and for CI runners, so nothing is compiled yet.
- **23 December 2026.** First compile: the harness, Core and the MongoDB, SQLite, Solana, Ethereum and Web3Core providers build with 0 errors on David's PC. The unit tests and the harness run are queued.
- **23 December 2026.** First harness run, on SQLite: a tree of 13 holons verifies and a leaf is proved against the root. Save times, median of 5 rounds of 300: insert 27.960 ms off, 28.973 ms on (+1.013 ms); update 26.488 ms off, 30.220 ms on (+3.731 ms). Metadata text grows from 340 to 563 characters. The PC was shared with other agents, so treat these as a first reading. The tamper check failed because its SQL wrote `Name` into a JSON column that may not hold it, and SQLite refused to read the row; the SQL is fixed in the harness and the integration test. The unit tests did not compile: a missing `using` in the boot loader, now fixed. The integration test project compiles.
- **23 December 2026.** First CI results, for the pushed stage 1 commit `1702563b`: 6 checks passed, 3 failed, 2 were queued and 1 was cancelled. Causes found and fixed: (1) the OCHAIN endpoints put the error status in the body but answered HTTP 200, and now send the real 400, 403, 404, 409, 413 or 503; (2) the endpoint test had the same bad tamper SQL as the harness, and edited base64 text as if it were plain; (3) the endpoint test left its SQLite provider in the process-wide manager, which broke three avatar and NFT tests; (4) nine new public manager methods were missing from the HyperDrive manifest; (5) one harness failure stopped the MongoDB run and the integration tests, so each now runs regardless. CI save timings on SQLite: insert 41.097 ms off, 48.670 ms on (+7.573 ms); update 45.452 ms off, 47.747 ms on (+2.295 ms). They do not agree with the PC run, so neither is final. None of these fixes has been run yet.
- **23 December 2026.** Harness on SQLite after the fix: the changed leaf is found and named. An app restart stopped the run during its timings, so there are no new timings and no result yet for the check that a save runs no extra SQL command. The timing run now uses 100 saves a round instead of 300.
- **23 December 2026.** Unit tests pass on David's PC, 68/68: Core 37, boot loader 4, API 7, STAR CLI 20. The integration tests compile. The harness on SQLite passes its tree, proof and tamper checks. Save times, median of 5 rounds of 100: insert 16.468 ms off, 17.839 ms on (+1.371 ms); update 20.304 ms off, 16.276 ms on (-4.028 ms). OCHAIN cannot make an update faster, so the noise on this PC is larger than the cost being measured. The new SQL command check counted 0 commands and failed: Entity Framework caches for one second that nobody is listening. The harness now waits that second; CI has yet to run it.
- **23 December 2026.** Pushed stages 1 and 2 (`35abf1e0e5`); CI was still queued at 11:07. Then merged Development again, in Core and here, because its avatar save fix (Core `90bbc5b`) made the pull request conflict. That fix does not touch the holon save path. The merge is compiled and tested locally before it is pushed.
- **23 December 2026.** The merge with Development builds and passes on David's PC: 80/80 unit tests (Core 49, of which 37 are OCHAIN and 12 are Development's avatar save tests; boot loader 4, API 7, STAR CLI 20). The SQLite harness passes every check, and a save runs no extra SQL command with OCHAIN on. Save times, median of 5 rounds of 100: insert 22.140 ms off, 12.106 ms on; update 15.059 ms off, 13.734 ms on. On being faster than off is noise from other builds on the PC.
