# HyperDrive workspace cleanup ledger

- 2026-11-30: Social Graph browser run 46511692106 verified all owned cleanup checks. Artifact 15422653137 inspected in memory.

- 2026-11-30: Manage billing and Plans outage browser runs passed all owned cleanup flags. Artifacts 15421243498 and 15421366805 were inspected without local extraction.

- 2026-11-30: Free activation run 46502374413 removed all owned test resources. Artifact 15420770273 inspected in memory.

- 2026-11-30: Mission creation 46497644307, signed-out checkout 46498672831 and Free in-flight renewal 46496544338 passed all five owned cleanup checks. Artifacts 15415791475, 15413599376 and 15413269920 were inspected in memory.

- 2026-11-30: Checkout renewal 46493634020, Quests 46493337871, Missions 46493371710 and Free activation 46494095833 each passed all five owned cleanup checks. Artifacts 15414455081, 15413930621, 15413242553 and 15413741745 were inspected in memory.

- 2026-11-30: [Holon Diff run 46441012499](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46441012499) passed all five cleanup checks, including isolated WEB5 exit and removal of its DNA and the owned Mongo volumes. Archive `15389064763` was inspected in memory.

- 2026-11-30: [Holon Designer run 46441291975](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46441291975) deleted its download and verified all five isolated cleanup flags. Archive `15390625125` was inspected in memory.

- 2026-11-30: [Account requirements run 46437726121](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46437726121) removed owned containers, network and ephemeral database contents. All five cleanup flags passed in archive `15388131614`, inspected in memory.

- 2026-11-30: [OAPP Launcher run 46436642852](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46436642852) closed both browser views, shut down the owned WEB5 process normally, and removed the owned containers, network, ephemeral Mongo volumes and WEB5 DNA. All five cleanup flags and the exact browser outcome were inspected in memory from artifact `15388651009`.

- 2026-11-30: [Binary Files run 46435568875](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46435568875) removed its browser download and verified the owned containers, network and ephemeral Mongo volumes were gone. All five cleanup flags passed in archive `15387496684`, inspected in memory.

- 2026-11-30: [Chain Explorer run 46434032211](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46434032211) removed the owned containers, network and ephemeral database volumes. All five cleanup flags passed, verified in evidence archive `15386497743`.

- 2026-11-30: [Expired reset browser run 46432900418](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46432900418) passed all five cleanup checks. Readback of archive `15386285677` in memory confirmed the owned containers and network were absent and ephemeral database volumes removed.

- 2026-11-30: [Subscription Admin retry run 46429424803](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46429424803) passed all five owned cleanup assertions. Artifact `15385216244` was read in memory and confirmed that the isolated containers, network and database volumes were absent. No local runtime or database was created.

- 2026-11-30: [Sync Delivery History run 46426378557](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46426378557) verified cleanup of the owned containers, network and ephemeral Mongo volumes. All five cleanup flags passed. Receipt archive `15381082533` was inspected in memory (SHA-256 `14b7d01f4fde759ff69b8c3b36ffe658defe59260f4a5c3faaaffc8230556bcd`). No local browser profile or database was created.

## 2026-11-30 — OPORTAL shell-worker browser cleanup

Two Windows headless verification attempts used disposable Chrome profiles. The first timed out and its profile was removed. For the second, five Chromium processes matched the exact owned temporary profile and were stopped before removing that checked path. Both temporary profiles were verified absent. The local attempts do not count as acceptance. The succeeding [isolated Chrome run 46423322547](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46423322547) closed its browser and loopback listener and removed its owned runner outputs. Retained evidence consists of Git and the CI run; no source checkout or user browser profile was touched.

Updated 29 November 2026 UTC. **Current:5/5reviewed inactive worktrees removed;894protected entries/29,245,391bytes preserved; latest30.63GiBfree (latest read-only recheck).** Previous ledger retained byte-for-byte in [the checkpoint archive](Archive/WORKSPACE_CLEANUP_LEDGER_CHECKPOINT_2026-11-29.md).

- 2026-11-29: GraphQL billing run 46286395879 passed all owned resource cleanup flags. Archive 15319838399 verified in RAM: 4103 bytes, SHA256 85a1360e476c5b0ba35ac9a3bd023c9038905ac7814a5fb8597f2e50233d56ec.

- 2026-11-29: Isolated MCP run 46275212349 removed owned WEB6/WEB4/Overpass/Mongo containers, network and database volumes. Archive 15315569139 was hash-verified in RAM.

- 2026-11-29: Places transport run 46271731509 passed all five combined cleanup flags, with normal WEB4 exit. Archive 15314158485 verified in RAM: 3911 bytes, SHA256 a75a3c160334f99d233f589911acd9c693ec37c0ae39874d8be96f2558ad4c4b. Standalone probe temporary files were removed.

- 2026-11-29: Native SQLite regression 46258304181 removed its disposable database directory after both providers closed. No local build or database. Temporary patch and Git index removed. TRX archive 15308498808 (1,395 bytes) retained.

Updated 29 November 2026 UTC. **Current:5/5reviewed inactive worktrees removed;894protected entries/29,245,391bytes preserved; latest30.63GiBfree (latest read-only recheck).** Previous ledger retained byte-for-byte in [the checkpoint archive](Archive/WORKSPACE_CLEANUP_LEDGER_CHECKPOINT_2026-11-29.md).

## Accepted Nile native continuation

Native46234560520passes52/52plus2provider-key modes with all raw native tables empty. The actual first-party image/container, volumes, fixture, caches and ignored outputs were removed;2981Bartifact verified in RAM, no local archive or extraction. Baseline now131/163,32rows remain; no local SDK/runtime/env/build/database/results or shared Atlas operations. Ordinary suite1218ms sync/2214ms async is not hosted latency. Protected source/config backups remain needed.

## Subsequent isolated Nile diagnostics

Current disk verification:34.87GiBfree; Git registers only C:/Source/OASIS2(active COSMIC) and C:/Source/OASIS2-hyperdrive(designated task checkout). No additional worktree, local runtime/SDK/environment/build/database/test output was created. Diagnostic46232593279(642Bartifact) and46233678970(634Bartifact) were hash-verified in RAM; each actual cleanup receipt confirms removed owned container/volume/image-if-new/cache/fixture/ignored outputs. The failing full storage cohort remains unaccepted. Session-profile diagnostic46234172881 and full native46234560520now both have hash-verified receipts with all owned cleanup true; their artifacts were read only in RAM. All private retained cleanup backups remain needed and protected; no shared Atlas operation.

## LanceDB CI continuation — 29 November2026

No local SDK/runtime/node_modules/build/database/environment created. Metadata-only npm lock generation directory/cache removed and uploaded blob verified. Real SDK/native/derived/protocol runs execute in disposable CI, with stopped owned workers and removed datasets, package caches, ignored build output and uploaded receipt folders. Two small accepted artifacts(2343B and846B) were hash-verified in RAM; no archive/extraction written locally. Published native baseline now130/163; historical counts below retain their original scope. No shared Atlas/535/543operations or new David actions.

## Emergency laptop cleanup

Removed 8,954 verified ignored/untracked compiler-output files from project bin/obj folders within C:/Source/OASIS2-dead: approximately 2.79 GiB. Checks found no running .NET/MSBuild/testhost/OASIS application processes. Individual files were removed after Git check-ignore confirmation because git clean dry-runs broadened even file selections to whole ignored bin directories. Source, tracked TestResults, DNA, keys and databases were preserved; 588 protected file copies across the inspected outputs were excluded.

Disk free reached 29.85 GiB after the first 1,800 files (2.62 GiB), and 32.4 GiB was observed later. Concurrent cleanup also freed space; it is not credited to this session. No local runtime, build, environment or download was created.

## Old worktrees — integration before removal

All five reviewed inactive checkouts were removed after source integration/reconciliation and private/configuration preservation. Main COSMIC/CQL and the designated HyperDrive task checkout remain active and protected.

| Checkout | Review |
|---|---|
| C:/Source/OASIS2-dead | Unique local commit1669afab removes45commented source files; ONODE.Core and STAR gitlinks differ from its original parent. All99comment-only root/ONODE/STAR deletions are integrated into Development b3834c4162d3148c55ccb5937eb55e1eab7e8ad8 after compiler CI46217706417 passed. REMOVED after integration:567protected files/20,602,285bytes preserved; source folder and Git registration independently verified absent. |
| C:/Source/OASIS2-miden | REMOVED after accepted-source/history reconciliation and Development ad8b20fe;45protected files/377,088bytes retained and verified. |
| C:/Source/OASIS2-trackers | REMOVED after5/5real public-read cases, combined shipping compile and Development ad8b20fe;45protected files/377,088bytes retained and verified. |
| C:/Source/OASIS2/.claude/worktrees/docs-hosting-9f52eb | REMOVED: HEADd91bf074 already in Development;91protected files/1,788,969bytes preserved under C:/Source/.cleanup-preserved-worktrees/2026-11-29/docs-hosting-9f52eb. Path and Git registration absent; preserved file sizes verified. CLI timed out; completion verified independently. |
| C:/Source/OASIS2/.claude/worktrees/web4-memory-654103 | REMOVED after reconciliation with existing094477f3and preservation of newer CQL changes in Development ad8b20fe;146protected files/6,099,961bytes retained and verified. |

## Remaining engineering work

Native provider baseline129/163, registry129/129, OPORTAL23/23selected journeys and45/45source inventory remain scoped. Netlify native qualification is not accepted. Shared Atlas and protected535/543unchanged. Owner actions remain in ACTIONS-FOR-DAVID.md. Read-only tool timeouts/reset did not authorize deletion; no old worktree was silently discarded.

## Resumed source-only cleanup

All99previously staged deletions are still entirely commented-out files in current shipping source (45root,31ONODE.Core,23STAR). All14affected projects have no explicit Compile Include. Current paired compiler qualification46217706417 passed; no native/backend suite replay. Source hashes and original commit identities are in OLD_WORKTREE_COMMENT_CLEANUP_2026-11-29.json. The original Git push timed out but remote readback later confirmed1634b687was published; no repeated Development push or history rewrite was used.

Compiler acceptance: CI46217706417 on e751cf80f1ae4ae72553bd1086658e9bc15f2b94. Original manifest validator and sync --check-ref passed, shipping STAR API/provider graph compiled, and owned CI outputs/cache cleanup passed. Compact399byte artifact15292273634 digestbe458668c4635d19162c712519056fe62e52ebf9917d7ff1dfa4d5a20c0acbd9. Zero backend calls/native replays. Two owned temporary files were removed; full private removal receipt is kept with the preserved configuration files, not in Temp. The verified batch is published as Development b3834c4162d3148c55ccb5937eb55e1eab7e8ad8; deployed revision acceptance remains separate.

## 29 November 2026 — removal in progress

The dead checkout inventory contains21,645files and1,441,102,815logical bytes;567protected file entries must be preserved before removal. Root status confirmed only the two reviewed private gitlinks. Two45-second status timeouts occurred before any mutation; the reusable helper now allows a bounded longer status check. The later check passed and preservation started. Do not count this checkout as removed until the receipt verifies its path and Git registration are absent. Fresh queued-run count was0before this documentation push. Main COSMIC/CQL and all remaining unique-work checkouts remain protected.

## 29 November 2026 — dead checkout removal verified

C:/Source/OASIS2-dead is absent and no worktree registration points to it. All567protected files/20,602,285bytes were preserved and verified under C:/Source/.cleanup-preserved-worktrees/2026-11-29/OASIS2-dead; original private commit patches are retained there. The initial Git removal timed out after partly removing the checkout, leaving a stale registration. An inspected prune dry-run selected only that registration; it was pruned. Residual deletion checked the exact absolute path, accepted Development commit and preserved-file receipt before removal. Final receipt records worktreeRemoved=true, pathAbsent=true, preservedVerified=true and zero registry entries. Logical checkout inventory was1,441,102,815bytes, with the protected bytes retained; this is not a physical allocation measurement. Latest drive free34.48GiB; concurrent changes are not credited. Both owned temporary cleanup scripts are deleted. No local builds, environments, runtimes or downloads were created. No new owner actions.

## 29 November 2026 — Miden history reviewed

Old Miden head0289f57c contains8commits/17paths already represented in accepted shipping source:10identical files and7superseded by reviewed shipping constructor, SDK session/journal ownership, packaging and CI changes. Existing native52/52+SDK lifecycle acceptance46106768815is retained without a backend replay. Original history is pushed as work/gpt-preserved-miden-history. The history merge selects the current accepted source at every reviewed conflict and changes documentation only. Physical checkout removal is pending the Development history batch and local-state preservation; no signing journal/key/store is deleted. See MIDEN_OLD_WORKTREE_RECONCILIATION_2026-11-29.json.

## 29 November 2026 — tracker and WEB4 memory reconciliation

Tracker CI46224020862on bcd32b7passed only the5changed public-read capabilities,5/5checks each;1851byte artifact15294978178digestbb4486a3cb9697f57e90f5e3344a449ac32cb872aed3ce252e496fa4114263bb. Old7accepted cross-chain/native suites not replayed. WEB4memory source is already represented by094477f3;6source files match exactly (including Dockerfile and typed DNA),2CQL files retain reviewed newer activation/registration fixes,16/16selected JSON sidecar settings match. Original memory/CQL guide/status documents are archived verbatim and old root history preserved on a dedicated ref. No source DNA or deployed settings changed. Native129/163unchanged. Miden inventory2846files/38.2MiB with45protected entries/0.36MiB; tracker2977files/39.64MiB with45protected entries/0.36MiB; WEB4memory16480files/677.06MiB with146protected entries/5.82MiB. No private unpublished branches found in the Miden/memory checkout submodules. Removal awaits the scoped Development history batch and protected-file checks. One small temporary inventory helper exists until removal completes; no environment/runtime/build/download created. No new owner actions.

## 29 November 2026 — shipping graph acceptance and protected task checkout

Compiler CI46224773016 on b045294passed the actual shipping STAR API/provider dependency graph with0errors; original manifest/sync checks and owned-output/cache cleanup passed.399byte artifact15295436881digeste16a792c23879fee37ef46650d5d1e79412b584f1d6aee34b590d438b1ec4c9e. No backend/native replay. A read-only audit of the designated HyperDrive task checkout found150uncommitted rows:119files exactly match current Development,5deletions are already present,19files differ and7private gitlinks need separate review. Keep that checkout and the active COSMIC/CQL main checkout; never reset/delete their unrelated work. Full metadata is outside source at C:/Source/.cleanup-preserved-worktrees/2026-11-29/OASIS2-hyperdrive/source-status-audit.json. Four small owned temporary helpers support inventory/removal/process inspection and will be deleted when the reviewed removals finish. Source, credentials, databases and tracked TestResults remain protected.

## 29 November 2026 — preserve concurrent COSMIC batch before removal

The first Development update stopped safely because peer93c5e412advanced21commits/Core685be921. All27owned changed paths are disjoint from that batch. Combined source087f8b73retains the exact peer Core/gitlinks/manifest and CQL source. Shipping STAR API/provider compiler CI46225987760passes0errors with original manifest and owned-output/cache checks;398byte artifact15295787494digest13320d0f5cfb87fcc384925cefe3739b9cf62e96224b780a8b6b1805c2cbf836. Earlier five public-read capability proofs remain source-identical and were not replayed; no native/backend replay. Integration will use an expected-head update, not a force push. Reviewed Miden/tracker/WEB4memory removals follow successful integration.

## 29 November 2026 — final removal verification:5/5

All five selected source folders and Git registrations are absent. Private receipts verify894retained entries/29,245,391bytes in C:/Source/.cleanup-preserved-worktrees/2026-11-29. Miden/tracker/memory removals returned success after Development ad8b20fecontained their reviewed histories and implementation. The earlier docs/dead Git timeouts and independently verified completion remain documented above. No active old-checkout runtime matched the pre-removal process inspection. A Windows DirEntry metadata issue produced zero device/inode ids; the guard stopped before moving anything, then inventories were regenerated using actual file stat identities. No guard was bypassed. Four new temporary inventory/removal/process/audit helpers are deleted, as were the two earlier helpers. No owned temporary helper, runtime download, environment or build output was introduced and left behind. Original private patches, source-history refs, compact CI evidence and protected local data remain intentionally retained. Only main COSMIC/CQL and the designated HyperDrive task worktree remain; do not reset/delete their unrelated source. Latest34.97GiBfree is a drive observation, not all credited to this agent. Native129/163unchanged; owner actions added:none.

## 29 November2026 — source inventory only, no laptop outputs

Rechecked34.56GiBfree; exactly two active registered worktrees remain. Five inactive reviewed worktrees remain absent;894protected entries/29,245,391bytes preserved privately. Provider inventory and OPORTAL status updates used remote Git objects and in-memory artifact reads only. No local runtime, SDK install, build, env, database, ZIP, extracted result or helper script was created. Offline CI46238086974 removes its owned inventory directory after publication; artifact15300985627(53,657bytes/SHA256650aa18362010142278661cb18cdb3eb91ecb5a5eecf6745ad697761d84f98ee) was verified entirely in RAM. Earlier failing source-inventory jobs also ran owned cleanup. Exact native receipt hashes changed only from recorded CRLF expansion to actual tracked LF bytes; accepted suites were not rerun. Native131/163unchanged; no new owner action/shared Atlas operation/protected delivery mutation.

## 29 November2026 — accepted Netlify runtime; all owned CI resources removed

Native46238679086 uses only an isolated unmodified official BlobsServer in CI. Cleanup confirms official server stopped, owned fixture/cache directory absent and ignored compiler outputs cleaned; uploaded compact receipt directory removed. Independent native data/metadata files0. Artifact15300966956/3058bytes/SHA256aeb70202d63cf5b588f3b84406bcac2f896eac357603c897a24de9f7afe48668 verified in RAM, no download/extraction saved locally. Five inactive worktrees remain removed, two active worktrees protected. No local runtime/SDK/build/env/database/test output created; no shared Atlas/owner action/protected delivery mutation. Native132/163; original failed API receipt retained without rerun.

## 29 November2026 — D1 native and shutdown verification

No local runtime/SDK/download/build/env/database/results created; latest34.52GiBfree/two active registered worktrees. Native46240324621passed52+fresh keys+legacy guard but its signal-based observation/cleanup failed; do not credit those cleanup flags. Miniflare's synchronous exit hook invalidated asynchronous SIGTERM observation. Lifecycle46240737109and46240942561establish owned request/public disposal and all cleanup true, while correctly rejecting an unsupported sqlite_version observer diagnostic. Final coupled46241178097establishes actual same-fixture native records0, closed server/public disposal and all owned fixture/cache/ignored-output removal, with uploaded compact receipt directory removed. SDK OS temporary paths are confined to the owned fixture. Artifact15302326007/3545bytes/SHA2568006b29027bbe34489b34ac65ebd38396da406e72096b49b69bdfe987cbade7c verified in RAM. Retained failed compact reports are necessary evidence; no ZIP or extracted files saved locally. Native133/163; no shared Atlas/protected535/543change/new owner action. Combined shipping STAR API compiler46241800658/sourcee35c30fc passes against Core7be9563b; owned outputs/cache absent and0backend calls.

Final source/compiler publication check:34.50GiBfree. Combined compiler46241800658confirms ignored outputs cleaned/cache absent/backendCalls0;399byte artifact15301744130/SHA2565be8462f5b0fb82388d3e8e040f3f606f514b68f3dd8550d10c23933ec4951a6 checked in RAM. No local ZIP, SDK, runtime, build, environment, database, TestResults or extra worktree created. Protected local receipts/source remain retained.

## 29 November2026 — D1 default-soft compatibility verification

Two changed native deletion modes46243576954only; no52/legacy-case replay. SDK native records0, public disposal/closed server and owned fixture/cache/ignored-output cleanup all true. Compact receipt directory removed after upload;2020byte artifact15303052463/SHA256046fb25056dfa09107762e99634d624104ab93d10518de3ef44f664827cdda94 verified in RAM. No local download/runtime/SDK/build/env/database/TestResults/new worktree. Last34.50GiBfree; two active worktrees protected/five inactive removed. Source-owned compact acceptance reports remain required and retained. No owner action/shared Atlas/protected delivery mutation.

## 29 November2026 — VercelKV ownership and OPORTAL temporary check cleanup

Latest read-only laptop check32.18GiBfree; only two active protected worktrees, no sizeable bin/obj outputs or local build/test processes. VercelKV CI46245994866passes2/2only changed ownership controls; root/submodule ignored-output cleanup and uploaded receipt removal all successful. No hosted/native backend calls or local Vercel build/runtime/env/results. Artifact1435B metadata retained; redirect TLS failure prevented independent archive read, no ZIP saved. Separate OPORTAL Data metadata source check used only two small disposable source/check files in C:/Source/.oportal-data-ui-check-2026-11-29; exact path validated, files removed in finally, directory absence verified. No download/package install/runtime/environment/database or retained test outputs. Do not label this as zero temporary files; cleanup was immediate. Protected receipts/source and shared Atlas535/543 remain untouched.

## 29 November2026 — search harness syntax check, immediate removal

C:/Source/.oportal-search-harness-check-2026-11-29 was absent before use. Two disposable source files total205,840bytes; existing Node syntax check/Python AST passed with no package install, bytecode, build, environment, database or backend request. Exact two paths and directory removed in finally; absence verified. Earlier metadata UI scratch was likewise removed. Shared typed-query/Core/MCP compilation is CI-only and pending. Own superseded WEB4 candidate46247654551was pending; cancellation requested, no peer run canceled. Two active worktrees/five inactive removed remain unchanged; no shared Atlas/protected535/543 mutations.

Search contract CI46248588524passed3/3and bothCoretargets/actualMCP0errors; backendCalls0. Owned root/submodule ignored outputs and uploaded receipt removal all passed. Raw305byte artifact archive remains unverified pending transport recovery; metadata/log/steps retained without saving files locally. Superseded own image46247654551is confirmedcancelled/completed; no peer run canceled. No local build/runtime/SDK/env/database/TestResults created; temporary source checks already removed.

## 29 November2026 — documentation checks and compact artifact recovery

C:/Source/.oportal-search-doc-check-2026-11-29 was absent before use. Three disposable source files totaling25,944bytes supported existing Node syntax/Python AST+literal/HTML-anchor checks; exact files and directory removed in finally, absence verified. Earlier54KBUI and205,840byte harness scratch directories remain removed. No local SDK/runtime/download/build/env/database/TestResults/new worktree. Compact artifacts15304383688(305bytes)and15303064857(1435bytes)now independently hash-verified and parsed in RAM; no ZIP/extraction saved. Vercel/search CIoutput+receipt cleanup were already successful. Actual DocsWebsite static HTTPS200equals committed source bytes; no API/shared Atlas/protected535/543request. Current own shipping image46249258698is a CI/GHCR resource for the pending native search journey, not a laptop download; canceled46247654551neverstarted a job/image. Last disk32.18GiBfree/two active protected worktrees, five inactive removed.

## 29 November2026 — ordinary API package and failed startup cleanup

Full-profile46250422335was an invocation-scope error before API/DB startup, no artifact; owned browser/runtime/cache/TLS absence verified. Correct ordinary API46250743458verified exact package5assemblies, owned package container absent/dataWrites0; Startup failed unsupported explicitSearchtariff before browser. All5Startupcleanup flags true, no owned containers/network/anonymous DBvolumes remained. Artifact15305731938(2745bytes/SHA256444f58968f82fc37baa8b33a3c594de2344706b0ae1ac36b752aba2a5cc84f7e) verified/read in RAM, no ZIP/extraction. Sanitized application log diagnoses tariff configuration, not inferredOOM; no resource limits changed. Final fixture syntax used only one163,350byte source file in the reused .oportal-search-harness-check-2026-11-29 directory; existing Node check passed, exact file/directory removed in finally and absence verified. No local build/runtime/SDK/env/database/TestResults/new worktree. Native/browser pending; no accepted suite replay/shared Atlas535/543changes.

## 29 November 2026 — latest old-worktree and output recheck

Git worktree inventory again contains only the active COSMIC/CQL main checkout and designated HyperDrive checkout; all five reviewed inactive worktrees remain removed after the integrations documented above. Five private cleanup receipts remain retained. Current drive free30.63GiB is an observation, not cumulative space reclaimed by this agent. Read-only scans found0bin/obj/TestResults files in the main checkout and91files/227,386bytes in the HyperDrive checkout, with no file over10MiB. These small source/evidence entries are preserved; no additional deletion was justified. No temporary helper, SDK/runtime/environment, build, database, archive or extracted result was created for this check. Concurrent active source and protected configuration remain untouched. Owner actions added:none.

## 2026-11-29 — Data search accepted on isolated shipping API

Data search CI46252470358/job141313612082 passes1/1 new journey against shipping image source5a6aa7c5a93c3c7fa5ef28696a7271f81f5809ec, digestsha256:0b01d066be4b55aa5436ea130b73f009691ba0e62ccd51b686b23049688934fa and OPORTALc13efb7240134ad13b06915e13426b2419124177. Real isolated Mongo verifies metadata match, hidden-filter reset, owner isolation, visible counts1/2, incomplete input without a request and actual provider-error propagation without fabricated test data;3search requests. Normal close passes. Selected representative cohort24/24 across45source surfaces; this is not whole-site100%, hosted acceptance, CQL certification or global HyperDrive acceptance. Provider baseline133/163 unchanged.

Actual typed JSON/MCP controls46248588524 pass3/3 with Core.NET10/netstandard2.1 and shipping MCP compilation. Actual physical Search tariff declaration regression46251532378 passes1/1; no pricing or deployed DNA change. The first native invocation selected the wrong image profile; the next uncovered the missing tariff whitelist declaration and stopped at Startup. Both are retained as failures, not counted as accepted. Final qualification uses the existing ordinary cql-api profile; package source/tag/digest and5assemblies verified. No resource-limit workaround, fake provider, hidden error or accepted-suite replay.

Archive15305619492 is4354bytes/SHA256d44a586424080da9f9c49caae26dcedfff1b63aed50c8ee4ef9c707e0e51c5f8; tariff archive15306710366 is290bytes/SHA25689e2091fa4c2773b846db9d2296cc219c0e6172bb7bcee2a2e183e5a07b588c8. Both independently hash-verified entirely in RAM. All owned containers/network/ephemeral DB volumes/process/DNA cleanup true; browser/cache/TLS removed. No local build/runtime/env/database/archive/output. Shared Atlas/protected535/543 untouched; owner actions added:none. Complex group parity in gRPC/GraphQL and hosted/MCP backend acceptance remain open. Prepared Data detail Copy ID/download source is separate and native acceptance remains pending.


## 2026-11-29 — Data detail clipboard and JSON download accepted

CI46253647827/job141317293517 passes1/1 new DataExport journey using actual OPORTALdev225fed9ef8f3a724572d613790009b4788f0fd7d, shipping API source5a6aa7c5a93c3c7fa5ef28696a7271f81f5809ec/digestsha256:0b01d066be4b55aa5436ea130b73f009691ba0e62ccd51b686b23049688934fa and verifier6f2e1f18f64c6f94feac69ee737fcec2b9177dee. A real owned API record is browsed once; actual browser clipboard matches its ID, actual downloaded JSON exactly matches the loaded API record including Unicode and metadata key case, independent point read confirms creator/record, and Back/normal close clears handlers/buttons/status. No extra record fetch by copy/export. Accepted CRUD/search journeys were not replayed; no image rebuild.

Selected representative cohort25/25 across45source surfaces; provider baseline133/163 and registry133/133 unchanged. Whole OPORTAL, hosted/paid/AI/device and global HyperDrive gates remain open. This is loaded-record download, not a recursive backup. Archive15307196767/4279bytes/SHA256c7fbac0da3aac779685d583ad0adc529f9b59c38f2bb9ed8f45903265b64bbd0 independently verified in RAM. Exact package source/tag/digest/5assemblies verified, API health/auth/browser true, exit0; ordinary cql-api profile does not claim teaching/CQL/hosted acceptance. All owned containers/network/ephemeral DB volumes/process/DNA cleanup true; browser/cache/TLS removal steps pass. No local runtime/build/environment/database/download/result/helper. Five inactive worktrees remain removed; two active protected checkouts, latest30.63GiBfree. Shared Atlas/protected535/543 untouched; owner actions added:none.

Run 46448456154 verified browser runtime and cache removal, all owned containers and network absent, ephemeral database volumes removed, and no WEB5 process or DNA left. Compact receipt 15392571735 was inspected in memory. No worktree outputs or shared Atlas activity.

Run 46447003014 passed its Remove owned browser outputs step after archiving compact receipt 15391104991. No local source or shared backend was used for this verification.

Run 46450880811 artifact 15395050068 was inspected in memory. All five owned cleanup flags are true, and the runner removed its browser outputs.

Run 46455179188 removed the downloaded PDF and its owned browser runtime. All five cleanup flags in receipt 15396396419 passed. Receipt inspected in memory.

Orders retry 46459343666 (15398770296) and Settings reload 46461230550 (15399605640) both passed all five isolated cleanup checks. Compact receipts were inspected in memory.

Child holon qualification run 46468577821 saved both owned MongoDB records, then failed in the parent detail flow. Its artifact 15402782132 was inspected in memory. All five combined startup cleanup flags passed, including removal of the disposable database volumes. The already accepted Data delete-cancellation journey was not replayed.

Child detail runs 46471609283 and 46469813445 and retention run 46470977939 all passed the five cleanup checks (artifacts 15404465981, 15402014011 and 15403396753). The receipts were read in memory. Retention reported purged in WEB4, and direct Mongo audit proof remains open.

Retention acceptance run 46475555413 passed all five cleanup checks (artifact 15405596623). The earlier targeted audit and Orders renewal runs 46472333752 and 46474804089 also cleaned all five resources (15405420875 and 15404619808). Receipts read in memory.

Orders native renewal run 46476603864 passed all five isolated cleanup checks. Artifact 15406101726 was inspected in memory.

My Subscriptions native renewal run 46478322683 passed all five isolated cleanup checks. Receipt 15406513981 was inspected in memory.

Chain Explorer reopen run 46478811728 passed all five isolated cleanup checks. Artifact 15405983345 read in memory.

Usage renewal run 46479067917 passed all five isolated cleanup checks. Receipt 15406742878 was inspected in memory.

Developer Portal runs 46482697004 and 46481378360 passed all five cleanup checks (15408303408 and 15408840850). Provider Health run 46482958090 could not background the original tab, but passed all five cleanup checks (15409261124). The earlier headed and headless attempts likewise cleaned all five (15406974873 and 15409015301). All receipts inspected in memory.

Initial WEB5 Quest run 46485135958 and Mission run 46485707051 both passed the five isolated cleanup checks (15407829302 and 15410791573). Creation had failed before either popup; these are cleanup receipts only.

### OAPP Map browser verification, 2026-11-30

Artifact 15424601746 from run 46513782124 confirms owned containers and network absent, ephemeral volumes removed, WEB5 stopped and its temporary configuration removed. Artifact inspected in memory.

Keyboard run 46515813149, artifact 15426181978, independently confirmed the same five cleanup conditions. Artifact inspected in memory.

### Windows disk cleanup, 2026-11-30

C: free space rose from 11.50 GiB to 37.26 GiB across the cleanup window. Removed one clean detached Claude worktree, jovial-kilby-9b0b1e, using Git after verifying its HEAD 3d50d3980c14 was in origin/Development, its submodules were uninitialized, and its dry-run clean found no extra files. Free space after that removal was 17.13 GiB.

Under the shared Windows build lease, removed aged Git-ignored .NET build and test binaries and compiler caches from OASIS2, OASIS2-cosmic, OASIS2-e2e and OASIS2-hyperdrive. Tracked files, initialized submodule outputs, recent build folders, configurations, databases and compact test evidence were excluded. A directory vanished during the main checkout scan; reran that checkout with missing-path checks and removed 1,813 additional generated files, with no locked files. Five worktrees remain because active or recent work could not be ruled out. Preserved the recent Visual Studio installer staging and reusable NuGet package cache.

### Isolated OPORTAL follow-up, 2026-11-30

OAPP Map filter 46517027733 (15424709294), OAPP Map renewal 46518706892 (15427071294), and Subscription Admin Analytics 46520043098 (15425259640) each passed all five cleanup checks. Archives inspected in memory.

### Avatar Search and Karma Ledger, 2026-11-30

Artifacts 15429967064 and 15429004594 inspected in memory. Both Startup receipts confirm owned containers and network absent, ephemeral volumes removed, WEB5 process stopped and temporary configuration absent. Package container absent and package-check data writes zero.

### Manage billing after renewal, 2026-11-30

Run 46527314849 artifact 15428374865 had all five owned Startup cleanup checks true, package container absent and zero package-check data writes. Inspected in memory.

### HyperDrive settings renewal, 2026-11-30

Artifact 15431791279 from run 46529929822 inspected in memory: all five owned Startup cleanup checks passed. No shared Atlas or local build used.

### Checkout recovery after renewal, 2026-11-30

Run 46530811894 artifact 15433135029 inspected in memory. All five owned Startup cleanup checks passed; package container absent and package-check data writes zero.

### Provider Migration renewal, 2026-11-30

Run 46534011123 artifact 15433153867 inspected in memory. All five owned Startup cleanup checks passed; package container absent and package-check data writes zero.

### HyperDrive Storage renewal, 2026-11-30

Run 46534474934 artifact 15433067943 inspected in memory. All five owned Startup cleanup checks passed.

### Files, app storage, Global Search and portraits, 2026-11-30

Artifacts 15435315367, 15433628191, 15434258231 and 15434228645 were inspected in memory. Each isolated Startup receipt confirms cleanup of owned containers, network, ephemeral volumes, WEB5 process and generated DNA. Files also deleted the owned test record and browser download.

### Gifts renewal, 2026-12-01

Artifact 15436766551 was inspected in memory. All five checks confirmed cleanup of the owned Startup resources.

### Subscription renewal, 2026-12-01

Opt-out artifact 15438495174 and summary artifact 15437232895 were inspected in memory. Each confirmed all five owned Startup cleanup checks.

### My Missions grouped menu, 2026-12-01

Artifact 15438102731 was inspected in memory. All five checks confirmed cleanup of the owned Startup resources.

### Catalogue tab links, 2026-12-01

Artifact 15439143741 was inspected in memory. All five owned Startup cleanup checks passed.

### OAPP Launcher permalink and graph handoff, 2026-12-01

Artifact 15440056220 was inspected in memory. All five owned Startup cleanup checks passed.

Artifact 15441035176 confirmed the same five cleanup checks for the separate Launcher renewal run.

### HyperDrive tab links, 2026-12-01

Artifact 15440532187 was inspected in memory. All five owned Startup cleanup checks passed.

Artifact 15439889248 confirmed all five cleanup checks for the isolated Sync deliveries renewal run.

### HyperDrive Overview renewal, 2026-12-01

Artifact 15441298485 was read in memory and confirmed all five owned Startup cleanup checks.

### Subscription plan readiness, 2026-12-01

Artifact 15441939127 was inspected in memory and confirmed all five owned Startup cleanup checks.

### Sign-in and side menu startup, 2026-12-01

Artifact 15443216495 was inspected in memory and confirmed all five owned Startup cleanup checks.

### Direct-link startup and WEB6 omission, 2026-12-01

Artifact 15443909233 was inspected in memory. All five owned Startup cleanup checks passed.

### First-open WEB6 model catalogue

Artifact 15443949674 was inspected in memory. All five owned Startup cleanup checks passed. The browser admitted the read-only catalogue only.
