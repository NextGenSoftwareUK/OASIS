# Test work log (Tess (Claude), MASTER_ROADMAP track 7)

Progress is done/total from `TEST_COVERAGE_INVENTORY.md`. Newest entry first. Branch `work/tess-coverage`.

## Progress table (2026-12-06)

| Kind | Done/total |
|---|---|
| Unit test project | 284/308 |
| Integration test project | 207/308 |
| Test harness project | 202/308 |
| All three | 189/308 |

## 2026-12-06 - why the total went 309 -> 290 -> 308 (no work was lost)

- 309 was the first full inventory (all submodule trees read from the main repository store).
- 290 came from my regeneration after the Development merge: I pointed the scanner at the worktree's own `modules` directory,
  which holds only some submodules, so the STAR ODK, WEB6, OGEngineClient and ONODEManager components (19 rows) vanished from the count.
  No test project was removed; the denominator was wrong, so every "x/290" figure since 2026-12-06 had too few components.
- Fixed: scan with `C:/Source/OASIS/.git/modules`. The real total is 308: the 309 minus one docs scratch project
  (`Docs/WIP/Mongo-Test-Traffic/deployment-check`) that no longer exists. The scanner and renderer now live in `Scripts/Testing/` with a
  note about the directory, and an explicit map (`test-project-map.json`) credits tests that live in another project.

## 2026-12-06 - what was added

- Unit: Apollo.Server (2), EdgeReleaseInspector (5), OASIS.Contracts (5), ARC.Membrane (1) built and run locally.
- Integration and harness: Shared.Maps against the real public OSRM and Nominatim services (2 tests plus harness, run, passing);
  OracleObjectStorage (Warp's projects, integration run locally, 1/1; harness needs an OCI account, see ACTIONS-FOR-DAVID
  `TEST-HARNESS-ORACLE-OCI-2026-12-06`); HoloOASIS Desktop, Unity and Edge integration projects and Desktop and Unity harnesses built;
  they need the CI Holochain conductor. The Unity native-storage workflow and the Edge replay workflow now run the per-variant projects;
  the Desktop job stays on the shared project because its conformance step expects the canonical and Desktop tests together (minimum 4).
  Counted as built, not run, until the dispatched conductor run reports.
- Defect fixed: `PsyberManager` (ARC.Membrane) returned `true` from every drawing call with no renderer behind it. It now throws
  `NotSupportedException` naming the call; the harness exits 3 while not implemented. Nothing in the repo used it except its harness.
- CI: 13 new unit projects added to `coverage.yml`; `coverage.yml` dispatched with `update_baseline` (run 47674119759) so the new
  baseline can be committed from its artifact; Holo Unity native storage workflow dispatched (run 47674122903).
- Not changed: Edge.ONET.Runtime and Native EndPoint.Edge keep their tests in `Edge.Runtime.UnitTests` (now credited by the map).

## Open

- Commit the new coverage baseline from run 47674119759's artifact; check the Unity conductor run once.
- Integration and harness gaps still open: Identity Holonym/ProofOfHumanity/SelfProtocol (need a CI EVM engine), AI and Maps provider services
  (need accounts), Core, Storage KeyValueStorage, Tools and Scripts and WEB7-WEB10 (Warp).

## 2026-12-06 - coverage baseline from run 47674119759 (passed); Holo Unity conductor run 47674122903 passed

- Run total: lines 41163/443271 (9.29%), branches 27747/254285 (10.91%). 26 newly measured projects added to the baseline.
- NOT lowered: 31 projects measure below their old floor (provider code grew without matching tests). Their old floors are kept, so the gate
  fails on them until tests are added. Open, Tess: raise coverage for these (old% -> now%):
  - NextGenSoftware.OASIS.API.Providers.AWSS3OASIS: 4.91 -> 4.37
  - NextGenSoftware.OASIS.API.Providers.ArcadeDBOASIS: 5.26 -> 5.19
  - NextGenSoftware.OASIS.API.Providers.BlockscoutOASIS: 42.51 -> 27.69
  - NextGenSoftware.OASIS.API.Providers.CassandraOASIS: 10.58 -> 10.06
  - NextGenSoftware.OASIS.API.Providers.ChromaOASIS: 2.07 -> 1.99
  - NextGenSoftware.OASIS.API.Providers.CloudflareD1OASIS: 6.31 -> 4.27
  - NextGenSoftware.OASIS.API.Providers.CockroachDBOASIS: 25.0 -> 2.56
  - NextGenSoftware.OASIS.API.Providers.CosmosBlockChainOASIS: 3.8 -> 3.46
  - NextGenSoftware.OASIS.API.Providers.CouchbaseOASIS: 7.88 -> 7.56
  - NextGenSoftware.OASIS.API.Providers.DragonflyOASIS: 60.0 -> 42.86
  - NextGenSoftware.OASIS.API.Providers.ElasticsearchOASIS: 6.3 -> 6.06
  - NextGenSoftware.OASIS.API.Providers.FlyIOOASIS: 90.91 -> 50.0
  - NextGenSoftware.OASIS.API.Providers.GarnetOASIS: 60.0 -> 42.86
  - NextGenSoftware.OASIS.API.Providers.KeyDBOASIS: 37.5 -> 30.0
  - NextGenSoftware.OASIS.API.Providers.MilvusOASIS: 4.23 -> 4.08
  - NextGenSoftware.OASIS.API.Providers.MinIOOASIS: 51.35 -> 30.16
  - NextGenSoftware.OASIS.API.Providers.NeonOASIS: 61.11 -> 22.0
  - NextGenSoftware.OASIS.API.Providers.NostrOASIS: 2.49 -> 2.44
  - NextGenSoftware.OASIS.API.Providers.OpenSearchOASIS: 5.16 -> 4.97
  - NextGenSoftware.OASIS.API.Providers.PineconeOASIS: 11.95 -> 10.85
  - NextGenSoftware.OASIS.API.Providers.PlanetScaleOASIS: 5.31 -> 5.25
  - NextGenSoftware.OASIS.API.Providers.PocketBaseOASIS: 7.41 -> 7.08
  - NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS: 5.46 -> 5.29
  - NextGenSoftware.OASIS.API.Providers.QdrantOASIS: 2.09 -> 1.99
  - NextGenSoftware.OASIS.API.Providers.RedisOASIS: 14.38 -> 13.68
  - NextGenSoftware.OASIS.API.Providers.ScyllaDBOASIS: 7.69 -> 7.42
  - NextGenSoftware.OASIS.API.Providers.TimescaleDBOASIS: 25.0 -> 9.09
  - NextGenSoftware.OASIS.API.Providers.TursoOASIS: 5.54 -> 5.66
  - NextGenSoftware.OASIS.API.Providers.UrbitOASIS: 48.73 -> 28.48
  - NextGenSoftware.OASIS.API.Providers.ValKeyOASIS: 60.0 -> 42.86
  - NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage: 4.05 -> 3.97
- HoloOASIS Unity integration now counts as built and run (conductor run passed). Desktop runs through the shared project; Edge replay is tag-triggered and not yet run.
- EdgeSQLite integration and harness added and run on a real SQLite file (restart persistence).

## 2026-12-06 - coverage gate red on Development (run 47695438308): cause found, tests in progress (paused for a PC restart)

- Cause confirmed: 43 projects sit below their floors; in every one the covered line count is unchanged and the total line count grew.
  Other agents added code (mostly the `ForOwnedSandboxQueries` read-only CQL sources) without tests. The measurement did not change. Floors stay.
- Fix: one refusal test pair per provider (`OwnedSandboxQuerySourceTests.cs`). Run and passing for CockroachDB, Dragonfly, Garnet, KeyDB,
  ValKey, MinIO, Redis, FlyIO and TimescaleDB (pushed in 39081fb2eb).
- NOT YET RUN: the same file for Neon, CloudflareD1, PocketBase, Cassandra, Couchbase, ScyllaDB, Elasticsearch, OpenSearch, PostgreSQL, Milvus,
  Qdrant, Chroma, ArcadeDB, Typesense, DynamoDB, ArangoDB, PgVector, Meilisearch, OracleDB, Weaviate, SQLServerDB, ClickHouse
  (committed unverified; Neon previously needed a 64-character password and 32-character timeline, which the new file supplies).
- Resume: run those 22 unit projects and fix failures; add tests for the dropped projects with no sandbox factory (UrbitOASIS, BlockscoutOASIS,
  Shared.S3, Pinecone, AWSS3, CosmosBlockChain, PlanetScale, Nostr, DenoDeploy, SOLANA, Shared.KeyValueStorage); dispatch `coverage.yml` on
  `work/tess-coverage`; merge into Development only when it is green; then copy the testing docs to master.

Correction, same day, from the build output before it was stopped:
- Run and passing: Neon, PocketBase, DynamoDB, ArangoDB, ArcadeDB, Cassandra, Chroma, ClickHouse, Couchbase, Elasticsearch (these are no longer "not yet run").
- CloudflareD1 and Weaviate did not compile (the factory is not on the provider class); their files are removed, to be rewritten.
- Qdrant's unit project fails to compile in `QdrantOASISUnitTests.cs` line 21 (CS0411), not in the new file; fix it.
- Still not run: Meilisearch, Milvus, OpenSearch, OracleDB, PgVector, PostgreSQL, ScyllaDB, SQLServerDB, Typesense, Qdrant.

### 2026-12-06, coverage gate (Tess (Claude))
- **Preflight before any local build or test:** `bash Scripts/Testing/check_holochain_pin.sh`. It checks that the sibling
  `C:\Source\holochain-client-csharp` clone is on `HOLOCHAIN_COMMIT` from `Docker/oasis-dependency-versions.env`. Leave that clone on the pin.
  A stale clone made the SOLANA unit project fail to compile (`CaptureTimedConductorSpans`); it is back on the pin and SOLANA is to be re-run.
- The gate did not count the provider unit projects: `coverage.yml` never ran them. All 43 are now in its list, with an owned replica-set Mongo
  and the Cosmos SDK bridge packages the Cosmos tests need. `coverage_summary.py` now merges reports by full file path.
- CloudflareD1 and Weaviate sandbox tests rewritten; the Qdrant unit project's compile error fixed. A local run of the 43 is in progress.
- Local run of the 43: fixed stale Oracle tests (ordering and prefix matching are native now), the Weaviate test and the Cloud Qdrant project.
  Cosmos, Shared.KeyValueStorage and part of SOLANA need the owned Mongo that CI provides; some SOLANA tests also need retained public
  source settings, still to be settled from the CI result.
- `coverage.yml` is not on `master`, so it cannot be dispatched; the run comes from a draft PR into Development. Merge only when green.
- The first coverage run on PR 556 failed because of a syntax error in `coverage.yml` (fixed in 501b111ef9).
- Urbit: contacts-v1 client and private book source tests (22/22). Blockscout: explorer read tests (11 passed, the live catalogue test is
  inconclusive without its retained source); fixed two Blockscout bugs they found (`SaveHolonsAsync(null)` threw, an unsupported metadata
  key returned an empty success).
- Inventory regenerated: unit 284/308, integration 253/308, harness 256/308 (mostly Warp's projects now in Development).
- Shared.S3: integration test and harness against a real MinIO (`shared-s3-native.yml`); both build, not yet run against MinIO (CI queue).
- Next for Tess: Shared.CrossChain and Shared.KeyValueStorage integration/harness, Neo4j.Driver.OASIS, Apollo.Server, ARC.Membrane, ONION,
  HoloOASIS.Edge harness, Core integration; then read PR 556's coverage result and add tests where floors are still missed.
- Core unit tests pass locally (5744, 4 skipped); Core is above its floor (43.72% against 42.74%).
- Urbit table reader tests added (28/28); Urbit locally 72.15% against a floor of 48.73%.
- Neo4j.Driver.OASIS: integration test and harness against a real Neo4j (`neo4j-driver-native.yml`); build, not yet run in CI.
- Still likely under after the CI run: CockroachDB and MinIO branch rates (new sandbox source branches need their compose engine).
- Shared.KeyValueStorage: provider base integration test and harness on a real S3 engine (build; run in the MinIO workflow).
- Shared.CrossChain: contract integration test and harness against Wormholescan and LayerZero Scan; both pass locally.
- Not done: HoloOASIS.Edge harness needs the native conductor and hApp set-up that its integration test uses.
- Apollo server: integration test and harness (the harness no longer waits for a key press); both pass locally against the real server.
  They found two real bugs, both fixed: the csproj `Exclude` held a line break, so the Node server was never copied into builds, and
  `StartServer` could not start npm by name on Windows (it now runs `node src/index.js`).

### 2026-12-07 - HyperDrive.Synchronization integration test and harness - Tess (Claude)

- Two real Edge SQLite devices, real HTTP transport, the real hosted processor on MongoDB: an offline edit stays in the outbox,
  is accepted when the node is up and reaches the second device. CI job `hyperdrive-sync-native.yml`.
- Result: builds locally; **not yet run** (needs MongoDB; Docker is not running here, so CI is the first run).

### 2026-12-07 - ONET integration test and harness - Tess (Claude)

- An Edge SQLite device syncs with the hosted processor on MongoDB through two real ONET nodes (signed, encrypted TCP) and
  `ONETHyperDriveSyncTransport`. Runs in `hyperdrive-sync-native.yml`.
- Result: builds locally; **not yet run** (CI is the first run).

### 2026-12-07 - OGEditorSDK unit, integration and harness - Tess (Claude)

- New projects; 4 unit and 1 integration test and the harness pass locally. CI job `ogeditorsdk-tests.yml`.
- Fixed two map sidecar bugs found by them: coordinates were written with the machine's decimal separator (invalid JSON on
  comma-decimal machines), and names containing quotes or braces were truncated or dropped on load.
- Open: `External Libs` and `EOSNewYork.EOSCore` (vendored, listed in `solution-coverage-ignore.txt`) are still counted as
  missing in the inventory; whether they leave the total is the Tech Lead's call.

### 2026-12-07 - STAR DNA, CLI, CLI.Lib and WEB5 API test projects - Tess (Claude)

- STAR ODK branch `work/tess-tests`: STAR DNA integration and harness (on disk), CLI integration and harness (real process),
  CLI.Lib CQL over real HTTP, WEB5 API harness (real Kestrel). All pass locally. CI job `star-tests.yml`.
- Fixed: an empty STAR_DNA.json loaded "successfully" with no DNA; it is now an error.
- Open: STAR ODK `work/tess-tests` must be merged to STAR ODK `Development` before the parent gitlink lands.
- STAR ODK merged nothing yet. Tech Lead message handled: duplicate PR 556 runs cancelled after the Development restore.

### 2026-12-07 - Edge ONET runtime integration test and harness - Tess (Claude)

- The runtime starts on a real ONET node, binds over HTTP, advertises and synchronizes with the hosted processor on MongoDB.
  Runs in `hyperdrive-sync-native.yml`. Builds locally; **not yet run** (needs MongoDB).

### 2026-12-07 - STAR Web UI integration test and harness - Tess (Claude)

- The integration project held no tests (it passed with nothing to run). It now relays a message between two SignalR clients
  through the shipping host; a harness does the same. Both pass locally. STAR-ODK PR 27, `star-tests.yml`.

### 2026-12-07 - Gate: no test project without tests - Tess (Claude)

- `Scripts/Testing/check_zero_test_projects.py` (with its test) and `zero-test-projects.yml`. Scan of every submodule: 0 empty
  projects after the STAR Web UI fix. The two WEB6 console test programs count because a workflow runs them.
- STAR-ODK PR 27: **CI not run.** Its own checks cannot start (private repo, Actions minutes used up) and `star-tests.yml` is
  not on Development yet, so no public workflow can run that commit. The tests passed locally.

### 2026-12-07 - OGEngine.Shared integration test and harness - Tess (Claude)

- Beam-in over real HTTP (success, 401, unreachable). Both pass locally. OGEngineClient branch `work/tess-tests`; merge it
  there before the parent gitlink lands. No CI job yet.

### 2026-12-07 - Placeholder harnesses replaced; OGEngine client and STAR gaps - Tess (Claude)

- Five harnesses were only the "Hello, World" console template and counted as done: API.DNA, API.Managers, Common, STAR and
  STAR.CLI.Lib. All five now run their component and pass locally. `check_zero_test_projects.py` fails on such a harness.
- New and passing locally: STAR integration test, STAR WebUI hub unit tests (7), OGEngineClient and OGEngine Client.Edge
  integration tests and harnesses. `star-tests.yml` runs them; **not yet run in CI**.
- OGEngine.Client.Tests (77 pass, 2 opt-in skips) now maps as the unit project for the client and its Edge profile.
  IpfsHttpClientTests is counted as a test project, not a component (total 308 to 307).
- Why the remaining gaps are open: `TESTHARNESS_RUN_LEDGER.md`, "Component test projects not written, and why".
- Merge STAR-ODK PR 27 and OGEngineClient PR 12 before the parent pins land.
- Also added: IpfsCore unit (4, published CID vectors), integration test and harness; Spectre.Console integration test
  and harness. All pass locally; added to `star-tests.yml`.

### 2026-12-07 - PR 556 failures and conflict - Tess (Claude)

- An old docs commit of mine had moved the ONODE Core and HoloNET-ORM pins back; restored to Development's on both branches.
- Merged Development into 556 (3e670bf8ea) and into work/tess-next.
- Map provider tests: the job did not check out holochain-client-csharp (HashgraphOASIS needs it). Fixed in the workflow.
- gitleaks: one finding was the Core commit id in the pin manifest; added its fingerprint to `.gitleaksignore`.
- Open, real bug: MinIO ignores If-Match on DELETE, so `S3ObjectBackend.DeleteUnchangedAsync` removes a record changed since it
  was read. The shared S3 job stays failing until this is fixed. Sent to the Tech Lead for the provider owner.
- New CI results for 556 are not in yet.

### 2026-12-07 - IPFS HTTP client tests and a bug - Tess (Claude)

- Bug fixed: `FileSystemApi.AddAsync` sent `hash=$sha2-512` and `cid-base=$base32` (a literal `$`), so a non-default hash or
  encoding was never honoured. A unit test reproduced it and passes with the fix.
- Added unit tests (2, pass locally), an integration test and a harness against a real Kubo daemon
  (`ipfs-http-client.yml`). The daemon runs are **CI only and not yet seen**.
- Checked 556: its six submodule gitlinks and the pin manifest equal Development's. The MinIO delete fix is with Atlas.

### 2026-12-07 - MinIO delete fix merged into 556 - Tess (Claude)

- Merged Atlas's `work/s3-conditional-delete` (0955f88c7d, e6e38cfa7d) into `work/tess-coverage`. Conditional deletes now
  leave a tombstone, so the shared S3 test empties its bucket with the SDK before deleting it.
- Shared S3 unit tests pass locally (7). The run against real MinIO is CI only and **not yet seen**.
- Also merged Atlas's a471e19a76 into 556 (the public S3 metadata view showed deleted records). Locally: shared S3 unit tests
  7/7; AwsS3 public metadata tests 12/13, the other needs a native source catalogue path that is not set here.

### 2026-12-07 - 556 conflict cleared - Tess (Claude)

- Merged Development into `work/tess-coverage` (5fbcb54338); the only conflict was this log. Gitlinks and pins equal
  Development's. 556 is mergeable again and its checks have started; **not merged**, the real MinIO run is not yet seen green.

### 2026-12-07 - OASIS Common error handling: two bugs - Tess (Claude)

- `HandleWarning` checked the error event, not the warning event, before throwing, so a subscribed warning handler was
  ignored. `HandleError`/`HandleWarning` with an inner result overwrote `IsWarning`, so an earlier warning was lost.
- Both reproduced by tests, then fixed on `work/tess-next` (not yet on Development). Common unit tests 15/15 locally.

### 2026-12-07 - MinIO test fixes merged into 556 - Tess (Claude)

- Merged Atlas's 15079ec297 (conformance and delete tests expect tombstones). Atlas reports the MinIO storage set 8/8 in
  Docker on the pinned release. 556 stays unmerged until the CI job is green.

### 2026-12-07 - PR 560 CI failures - Tess (Claude)

- Fixed on 560 (c11050dfc5) and 556 (9609747680): Qdrant and Weaviate jobs pointed at a folder that does not exist; the
  MinIO job ran native CQL and delete tests without their settings; six test projects (560) were in no solution.
  Solution check passes locally; the jobs are **not yet seen green**.
- Open: the coverage gate fails for about 25 providers. Native CQL code added since the baseline of 6 December is only run
  by real-engine jobs, which the gate does not measure. No floor lowered; the Tech Lead has been asked how to proceed.

### 2026-12-07 - Counting real-engine runs in the coverage gate - Tess (Claude)

- Tech Lead's decision: count real-engine runs, lower no floor.
- Built on `work/tess-engine-coverage` (1fc3587787, based on 556): `Scripts/CI/engine_coverage.py`, a shared action
  `.github/actions/engine-coverage`, and the gate merging reports by line. A report is found only by the hash of the
  provider, everything it references (shared Core included) and the pinned companions; test changes also invalidate it.
  Wired to Pinecone, Tigris and VercelKV in `storage-native-cql.yml`.
- Verified: 5 new tests pass; collect and stamp work on a locally published Pinecone test build. **Not yet run against an
  engine in CI**; no engine job was added or rerun for this.
- Limit: a Core change makes every engine report stale, and the engine workflows are not triggered by Core changes, so
  those providers then read "not measured" until their job runs again.
- **The gate stays red. Progress 0/47** (the earlier "about 25" was a miscount from a truncated log; 47 assemblies are
  below their floor on 560's run): AWSS3, ArangoDB, ArcadeDB, Blockscout, Cassandra, Chroma, ClickHouse, CloudflareD1,
  CockroachDB, CosmosBlockChain, Couchbase, DenoDeploy, Dragonfly, DuckDB, DynamoDB, Elasticsearch, FlyIO, Garnet, KeyDB,
  Meilisearch, Milvus, MinIO, Neon, Nostr, OASIS Core, OpenSearch, OracleDB, PgVector, Pinecone, PlanetScale, PocketBase,
  PostgreSQL, Qdrant, Redis, SOLANA, SQLServerDB, ScyllaDB, Shared.KeyValueStorage, Shared.S3, Tigris, TimescaleDB,
  Turso, Typesense, Urbit, ValKey, VercelKV, Weaviate.
- Next: unit tests for the query, mapping and error code that needs no engine, then roll the action out in batches.

### 2026-12-07 - Urbit native data reader tests and a fix - Tess (Claude)

- First of the engine-free tests for the red coverage gate: the reader against the Eyre exchange on a loopback socket.
  They found the login cookie being sent twice; fixed. Urbit unit tests 41/41 locally, on `work/tess-engine-coverage`
  (37aa91dcae). Whether Urbit is back over its floor is **not yet measured** by the gate.

### 2026-12-07 - Engine workflow edits agreed with Cosmo - Tess (Claude)

- Cosmo (Claude) has no pending changes there; Tess makes the edits, from current Development. For the rollout: keep the
  logger names and results directories (some jobs parse their trx) and only add `--collect`; `minio-native-storage` has a
  second `dotnet test` whose log is checked; `run_d1_native.py` and `run_workers_kv_native.mjs` run the tests from scripts;
  batch the edits into one push because a matrix edit queues the whole matrix; cancel only own runs.

### 2026-12-07 - Correction: why the coverage gate is red - Tess (Claude)

- The 47 drops were measured on 560, which uses Development's `coverage.yml` (17 test projects). 556 runs 72, including
  the providers' own unit tests: locally ValKey covers 13/14 lines and TimescaleDB 10/11, against 42% and 9% in the red
  run. 556's coverage run passed on 6 December. The earlier explanation (engine-only code) was incomplete.
- So merging 556 should clear most drops. Engine-report rollout is held until 556's coverage run
  (47772457334, queued) shows which assemblies are still below. Progress stays 0/47 until measured.

### 2026-12-07 - Paused for a PC reboot - Tess (Claude)

Resume here when the Tech Lead says so:

1. Engine-report proof: `storage-native-cql` run 47775503614 (Pinecone, Tigris, VercelKV) on `work/tess-engine-coverage`.
   If green, check the three `engine-coverage-*` artifacts exist.
2. The measurement of the 47 assemblies with their own unit tests was stopped after 4; rerun it for all (each
   `<assembly>.UnitTests` with `--collect:"XPlat Code Coverage"` on `work/tess-engine-coverage`, then compare with
   Development's and 556's floors) and write engine-free tests only for those still below.
3. 556: merge only when its checks, the MinIO job included, are green (coverage run 47772457334). Then watch 560.
4. `work/tess-next` still waits for STAR-ODK PR 27 and OGEngineClient PR 12.

### 2026-12-07 - Checks failing on every pull request - Tess (Claude)

- Causes: the Moralis test harness was in no solution (fixed, PR 572); Qdrant and Weaviate jobs pointed at a folder that
  does not exist (fixed in Atlas's PR 569); Development's coverage run leaves out the providers' own unit tests.
- Coverage fix on `work/tess-green-gate` (df1484ab94, not yet a pull request). Measured with each provider's own unit
  tests only: **36/46 at or over floor**. Below: AWSS3, ArcadeDB, Blockscout, CockroachDB, DenoDeploy, MinIO (branch
  rate), PlanetScale, Tigris, Turso, VercelKV. Cosmos, SOLANA and KeyValueStorage unit tests fail in that run; Cosmos
  needs the npm step the coverage job has.
- 556's own failures: a bad Weaviate project path in its `coverage.yml` (open, Tess); MinIO unit tests (fixed in 569 by
  Atlas); SOLANA and KeyValueStorage (open, Tess).
- Engine-report proof run 47775503614: Pinecone and Tigris published reports; VercelKV failed (Cosmo has fixed it).
- Next: fix the SOLANA and KeyValueStorage failures, cover the ten still below, then open the coverage pull request;
  merge Development into 556 after 569 lands.
- Cleaned build output; the worktree is 738 MB.

### 2026-12-07 - KeyValueStorage and SOLANA failures - Tess (Claude)

- KeyValueStorage: 16 failures came from Warp's 7b5290fc2d putting the exception message into the conformance report's
  failure type; restored to the type name (519c9112f7 on `work/tess-green-gate`). The 17th needs Mongo on 27017, which the
  coverage job now publishes. Locally 1671/1672 (no Mongo here).
- SOLANA, 13 of 831: two native tests need public source settings (`SolanaPublicAccountsNative`,
  `SolanaPublicCSharpDemoNative`), 8 billing tests need the job's Mongo, and 3 are real mismatches
  (historical-version exception type, avatar tombstone send count), handed to Atlas.
- Open before the coverage pull request: those 3; leave the two native categories to their own jobs; the ten providers
  below floor.
- Build output cleaned.

### 2026-12-07 - Coverage pull request opened - Tess (Claude)

- Draft PR 576 (`work/tess-green-gate`, fa08454251): provider unit tests in the coverage run, no floor lowered. Its CI
  run is the measure of what is still below floor.
- The two public-network SOLANA tests are left out of that offline run. **No workflow runs them**; Cosmo has been asked.
- Open: the two SOLANA mismatches (Atlas, own pull request); any provider still below floor in 576's run.

### 2026-12-07 - SOLANA failures, where they stand - Tess (Claude)

- Atlas fixed the two mismatches in PR 575 (stale test expectations). Cosmo added a real-network `solana` job for the two
  public tests (queued, not yet proven).
- **Open, Tess:** the 8 `SolanaChainIndexedBillingTests.RealSqlAndCanonicalSolanaReads...` (http-* modes) get
  `USAGE_PROTOCOL_UNAVAILABLE`; they use an in-memory outbox (`EvidenceProxy`), so look for a ledger operation the HTTP
  usage path now calls that the test does not answer, or a real break in that path. They keep PR 576 red.
- Next after that: read 576's coverage run for providers still below floor; merge Development into 556 once 569 lands.

## 7 December 2026, later - Tess (Claude)

- SOLANA billing tests: cause was the test ledger stand-in missing EnqueueAndClaimAsync (not a product break, correcting the earlier entry). Fixed, 15/15 pass, on PR 576 (f5d690024b).
- PR 572 merged. Development merged into PRs 556, 560 and 576 (solution entries from both sides); CI not yet read for the merges.
- STAR-ODK PR 27 and OGEngineClient PR 12: gitleaks never started (Actions billing), noted on David's existing entry.
- Split with Atlas: Tess keeps SOLANA unit tests (open: 2 retained-source tests); Atlas takes the other provider unit projects.
- Next: read 556 and 576 CI, then the 2 retained-source tests, then providers still below coverage floor.
- PR 556 (7053758d26): merged Development again, took Development's copy of Atlas's WORK_LOG (no edits of mine there), added EdgeSQLite integration and harness to the solution (Solution Integrity listed them as in no solution). CI for 556 and 576 queued, not yet read.

## 8 December 2026 - Tess (Claude)

- PR 556 (ci-cd.yml): Qdrant, Weaviate and MongoDB matrix entries now filter out the CQL-native, Linux Mongo demo and avatar-name-claim tests, which need environments their own workflows provide.
- PR 576: PsyberManager and the ARC.Membrane harness fix (5d05866818); map-platforms workflow now checks out the pinned holochain-client-csharp (25c21a255f), which cleared the map job; merged current Development again (0ed23638cd, solution entries from both sides). CI re-running; Tech Lead merges 576 first, then I bring 556 up to date.
- PR 598 (flaky tests): eight WebAPI unit test classes that touch the global ProviderManager now share one non-parallel xUnit collection. Full ONODE.WebAPI suite (excluding Category LocalMongoSoak, operator-only) passed 3 runs in a row, 1492 passed. The four named tests also passed before the change here, so the leaked-SQLite-registration theory from the security audit session is not ruled out; bisect if CI still flakes.
- Open: read 576 and 598 CI (once per 10 min); 556 conflicts with Development until 576 merges; coverage gaps wait for the CI report.

## 13 December 2026 - Tess (Claude)

- PR 598 merged: eight WebAPI unit test classes plus AccountSurfacePolicyTests share one serial "COSMIC hosted global state" collection (the probe showed the registry going empty after AccountSurfacePolicyTests, which swaps ProviderManager._instance; its collection had been orphaned by the first 598 commit). 3 clean full runs, 1545 passed. The audit's original red state never reproduced in this tree.
- PR 606 merged: StarnetServerFilesTests used an undefined collection "OASIS singletons"; now defined non-parallel. ONODE.Core unit suite: 5/5 runs failed before (OnlyTheServersOwnRandomFoldersCanBeUsed), 5/5 pass after (317/317).
- PR 556 (head cfa6674b19): merged Development again (ci-cd.yml, coverage.yml, map workflow and solution conflicts resolved toward Development, 556's additions kept, duplicate matrix filter keys removed). Real defect found by the CI coverage and validate jobs: MessagingPush.AllowedEndpointHostSuffixes lacked ObjectCreationHandling.Replace so DNA load doubled the list (4 hosts became 8). Fixed, with a regression test; the DNA roundtrip assertion now prints both documents. This also fails Development's coverage until 556 or this fix lands.
- Remaining 556 failures are Development's own: Solution Integrity (7 submodule pins trail their Development heads) and validate-npm-package (WEB6 MCP_TOOL_CATALOG.md drift; WEB6 Development already regenerated it). Fix is bumping the pins plus sync_railway_dependency_manifest.py, which changes what Railway builds, so left to the Tech Lead.
- Open: read 556 CI once it finishes; coverage gaps wait on its report; TestHarness items after that.

## 14 Dec 2026 - Tess (Claude)

- PR 615 merged (567cd68008): .gitmodules branch = Development, Microsoft.Bcl.Cryptography pinned to 10.0.16 in SubscriptionLedger.ProtocolTests (Security Scan GHSA-jhxf-6qff-p2jg), DNA push host list replaces the default, three fixture-only native import tests (Agave, Neon compute, Fly Flex) tagged NativeEngineFixture and excluded from the offline coverage run. The coverage no-drop gate stayed red on Development itself (same drops), so 615 merged with coverage red on the Tech Lead's decision; excluding the three tests causes none of the drops.
- PR 625 (CockroachDB branch coverage 40% vs 100% floor): internal connection seam in the owned-sandbox probe, four real-engine tests, coverage.yml starts a single-node CockroachDB on the host network (insecure mode only listens on loopback). Open until CI shows the branch rate.
- PR 629 (AWSS3OASIS 4.23% vs 4.91%): the S3 public-metadata tests live in AWSOASIS.UnitTests, which the coverage run never ran; now run with fixture-only categories excluded. AWSS3 no longer appears in the drop list on that PR's run.
- PR 632: map-platforms-unit-tests.yml was red on Development (platforms job lacked submodules and the private token; Mapbox style import needs its pinned exports, now category MapboxStyleNative).
- PR 556 (head c010b2aca9): Development merged; coverage.yml now also runs MapPlatforms, OasisDnaTrim, CrossChain.ProtocolTests (fixed: 114 pass, no silent skips, categories LiveNetwork and QualifiedCatalogue explicit), EdgeReleaseInspector unit and integration tests, MongoReplicaSetCoordinator unit and integration tests (local replica-set container, never Atlas), and the Web7-Web10 WebAPI.UnitTests projects. New EdgeReleaseInspector and Coordinator integration and harness projects are in the solution. gitleaks: no leaks on the current range (local scan).
- Open: PR 556/625/629/632 CI; Web7-Web10 controller and startup tests after 556 merges; MongoReplicaSetCoordinator line floor (25.71%) if CI leaves it short; remaining drops after 625/629: ONODE.Core, DenoDeploy, DuckDB, MinIO, Nile, PlanetScale, RavenDB, Solr, Supabase (Supabase next). Floors unchanged. gitleaks installed per user via winget.

## 14 Dec 2026 (evening) - Tess (Claude): stopped at the 88% weekly ceiling

Open PRs (all pushed, CI pending or coverage-only): 556 (tests the gate needed, Development merged at ee39e54e01), 632 (map CI: WRLD3D and GO Map fixture tests tagged NativeEngineFixture), 638 (Supabase, DuckDB, Nile, RavenDB, Solr unit projects added to coverage.yml, Development merged), 646 (gate self-test no longer prints deliberate drops), 649 (real tests for Turso and VercelKV). Merged: 615, 625, 629.

Pushed, no PR yet: work/tess-coverage-shards (10-shard coverage workflow plus 62 opt-in tests tagged NativeEngineFixture, ENSOffchain LiveNetwork, Elrond/TRON/HoloOASIS skips removed; open after 556 lands, not stacked) and work/tess-startup-auth (startup-authentication fixture runs on a dev-marked host; needs fix/register-verification-token merged to pass).

Next, in order: read the coverage gate on the Development run once it completes and write real tests only for drops still red (Web10, XRPL, Waku, Temporal, Tableland, OasisDnaTrim); open the shards PR; then ONODE WebAPI.UnitTests (292-file project canonical, fold in the older TestProjects one) plus ONODE.Core.UnitTests into the core shard, isolating the shared ProviderManager.Instance state behind the 5 order-dependent failures. Tess now checks CI at most every 30 minutes. Cleaned up: helper worktrees and branches, bin/obj outputs, scratch files.

## 20 Dec 2026 - Tess (Claude): resumed after the weekly reset

- Closed my duplicate PRs 669 (MinIO, same as 667) and 671 (Blockscout live test, same as 668).
- PR 674: real tests for DenoDeploy (14), PlanetScale (26) and MinIO (59 in project). PR 675: ONODE.Core full unit project (332 tests) added to coverage.yml plus 5 ServerFiles tests; fixed a Linux-only failure in one (host id sanitising: ':' is valid on Linux), `06d71fe82c`.
- PR 685: the HyperDrive executor replay test leaked a mock provider into ProviderManager.Instance outside the serial "COSMIC hosted global state" collection; it now joins the collection and unregisters. The 5 order-dependent failures reported by another session did not reproduce on Development fe93c79cb5 (two full runs, 0 failed, 1606 passed, 165 skipped), so this is a plausible polluter, not a proven one. Next suspect if they recur: CosmicDataControllerHttpTests.WithHost restores only IsAutoReplicationEnabled.
- Open: older PRs 556/632/638/646/649 need Development merged in once 667/668/670 land; then shards PR (after 556), then ONODE consolidation PR; startup-auth branch waits on fix/register-verification-token. One timing flake seen once: AccessLogShutdownAcknowledgementTests (5 s waits under CPU starvation), unfixed.

## 23 Dec 2026 - Tess (Claude): CI cost fix, stale NFT tests, local runs

- PR 731 (deep audit finding 17): concurrency groups on the 547 push/PR workflows that had none, a lint that requires them, a docs-only filter for the usage protocol, submodule bump 48/day to 2/day, plus #559's docs-only PR skips for Code coverage and CI/CD (#559 closed, Warp's branch kept). Not moved from #559: Edge Runtime filters/caching and the Espresso test changes. Awaiting the lint in CI, then merge with [skip ci] (341 changed workflows list their own path, so a plain merge would start them all).
- PR 675: the full ONODE.Core unit project had 9 failing NFTRecipientWalletTests (never in CI, stale after the mint-wallet hotfix). Rewritten for the current contract (`e286f68a34`); only CI can verify it.
- Local runs while Actions was stalled, all passed: Turso 23, VercelKV 8, DenoDeploy 14, PlanetScale 26, MinIO 59, Supabase 57, Nile 6 (posted on PRs 649, 674, 638). Local builds then stopped on the Tech Lead's instruction (disk and memory).
- Shards branch rebuilt on current Development (local `work/tess-coverage-shards2`, not pushed or validated); opens after 556 merges, then the ONODE WebAPI test consolidation.

### 23 Dec 2026 (later) - Tess (Claude): CI queue and audit batch 13

- Cancelled 101 superseded and coverage runs on work branches (queued 263 to 187); the queue was back to 256 once new PRs started their checks.
- PR 735 (audit batch 13): linux-x64 images, .dockerignore test folders, narrower AutoMapper scan and policy query, garden reward index, idle-aware Mongo client with a test, watch-path script, a workflow that builds the seven images. Not compiled locally; waiting on CI.
- Branch `work/tess-ci-fewer-runs` (`33c1f420b7`): coverage once a day, and pull requests run only the provider jobs they change (ci-cd.yml 55 jobs to 21-23). PR opens after 731 merges. The coverage schedule needs the file on master.

- 23 Dec, Tess (Claude): PR 731 merged (13b0bb05a7). PR 740 open (daily coverage including the large WEB4 suite; PRs run only changed providers). PR 735: a local build found a compile error in the new test, fixed in 88ff4aed94; idle-aware client, garden and access-log tests 37 passed, 1 skipped, 0 failed. Image builds still waiting on CI.

## 24 Dec 2026 (UTC) - PR 709 and coverage follow-ups - Tess (Claude)

- PR 709 (Holochain client pin without the vulnerable YamlDotNet, plus PR 708's Mongo concurrent-save test): Security Scan, Mongo provider job and MinIO pass. Not merged yet: Integration Tests still queued at 02:54 UTC; coverage and Solution Integrity failed (Solution Integrity because the branch is older than Development's submodule pins, per the Tech Lead).
- Blockscout coverage failure: `Live_explorer_activates_and_returns_mainnet_block_one` calls eth.blockscout.com, which answers 403 with a challenge page (also from the dev PC). PR 668 takes it out of the offline coverage run. A weekly/manual live-explorer workflow is being added, not yet committed or run. The provider's default base URL is that host; the Tech Lead is asking the provider session to check it.
- Next, after 709 merges: PRs 668, 638, 649 and 674 go onto one branch with the live-explorer workflow, as one PR. Their coverage runs were cancelled, so their floors are not yet confirmed by CI.

## 24 Dec 2026 (UTC) - CI failures from PRs 762 and 727, WEB7 session purge - Tess (Claude)

- PR 788 and OASIS-WEB6 PR 80 regenerate the stale REST transport GraphQL files. The other 727 failures are covered by SDK draft OASIS-API-Javascipt-Package-WEB4 #19 (plus a later SDK pin bump), OASIS #767 (MCP account tools) and #781 (workflow concurrency group). The ledger protocol project is repaired by #781; the MCP catalogue already has a generator and a CI drift check; #775 adds unlisted projects to the solution.
- PR 735: fixed two real bugs found by CI (`dotnet restore` rejected `--self-contained` in seven Dockerfiles; a ledger test still expected apps without overrides). Not yet CI-verified.
- PR 792: the WEB7 session purge listed sessions as an anonymous reader and so purged nothing. The review (OASISDocs Security) then found that a record with missing details would have been deleted, including a Permanent one. The fix reads the deciding fields strictly, skips and counts unreadable records, and adds two tests. Tests queued for a local run; not pushed, so 792 must not merge yet. No record found that the purge script was ever run.
- PR 709: still not merged; Integration Tests was queued at the last check (07:39 UTC).

### 24 Dec 2026, later - Tess (Claude)

- PR 709: Integration Tests and MinIO passed. Not pushed again: Solution Integrity also fails on Development (DenoDeployOASIC and Web7SignalPurge are in no solution) until PR 775 merges; the Development merge is ready (fcc873a8af) and passes the pin checks.
- Coverage on PR 709: besides Blockscout being unreachable, 11 projects are below floor (ONODE.Core, DenoDeploy, DuckDB, MinIO, Nile, PlanetScale, RavenDB, Solr, Supabase, Turso, VercelKV). "OASIS.Core < 100.01" in the job log is the gate's own unit test, not a real result. Follow-up: the combined coverage PR (668, 638, 649, 674), then tests for what is still below.
- OASIS-WEB6 PR 80 merged (GraphQL operations and MCP tool catalogue, both were stale output); PR 788 now pins it.
- PR 792: the strict purge fix and its two tests are waiting on a local test run.

### 24 Dec 2026, evening - Tess (Claude)

- PR 792: strict purge fix and two tests pushed (f3d1ed6cd8). STAR WebAPI test fixture fix is STAR-ODK PR 65. Neither is compiled or run locally: the .NET 10.0.404 compiler crashes on this PC (ExecutionEngineException, "Illegal instruction") building Core and HoloNET-ORM. CI must pass before either merges.
- YamlDotNet advisory is covered by PR 709. PR 709 stays unpushed until PR 775 merges.

### 24 Dec 2026, late - Tess (Claude)

- CI queue: draft PR 824 stops a dependency pin change starting every provider workflow (on a push to Development, Core 97 to 16, Libraries 78 to 12). The other 120 run on the following night, or by hand with Scripts/CI/pin_full_run.py until the workflow reaches master. Approved by the Tech Lead; merge waits for secret scan run 51643734368.
- PR 792 and STAR-ODK PR 65 still wait for CI. PR 709 still waits for PR 775.

### 24 Dec 2026, CI speed - Tess (Claude)

- One snapshot: 353 runs queued, about 6 jobs running; the Free plan documents 20. Cause not explained; support question in ACTIONS-FOR-DAVID.
- Draft PR 827 (WEB7 tests once per commit), PR 828 (drafts not tested and say so; native CQL restarts only when affected; marked ready), draft PR 829 (ONODE and STAR unit tests once; waits for a green Code coverage on Development). None has passed CI yet.

### 25 Dec 2026 - Tess (Claude)

- PR 824 secret scan passed (run 51643734368); ready for the Tech Lead to merge.
- STAR-ODK PR 65 proven: coverage run 51642333364 passed STAR WebAPI 150/150. Its only failed test project is BlockscoutOASIS.UnitTests (live explorer).

## 25 December 2026 - gap tests (Tess (Claude))

- Inventory now generated by Scripts/CI/test_inventory.py: unit 270/305, integration 254/305, harness 255/305, all three 246/305.
- Added on work/tess-coverage-gaps: clan lifecycle and item transfer, second STARNET version, edit by id, whole and chunked file uploads over HTTP, stored list round trips. First CI run pending; nothing built locally.
- Added Core's first integration test project (holon lifecycle, avatar inventory). The solution tool dropped configuration lines for a project the solution no longer lists.
- Coverage gate: the 100.01% "OASIS.Core" line is the output of test_coverage_summary.py, not a baseline figure, so nothing in the baseline changed. Web7/8/9 Core integration tests now run in the coverage job; short tests added for the providers and STAR CLI Lib that had dropped. Not run yet.
- #831 merged: Development brought into the coverage branch, #827 (b026118dc3) and #828 (80921ed748). Nightly pin run not started: 286 runs queued (its limit is 20); start it once the queue is short.
- Added stored-file tests to Core IntegrationTests (byte-for-byte round trip, metadata, delete, owner only) and put that project in the coverage job. Not run yet.
- WEB5 skips: STAR tests now boot on MongoDB and SQLite; idle tests get servers in CI; explorer read moved to Blockscout integration; CI fails on unlisted skips (two Urbit tests listed). Not run yet.

## 2026-12-25 — missing non-provider test projects (Tess, Claude)

- 74 unit, integration and harness projects written and added to the solution, on branch work/tess-test-projects (submodules use the same branch name). Unit 290/305, integration 281/305, harness 283/305, all three 278/305. Nothing built or run yet.
- Web7/Web8 Core behaviour tests added. Coverage figures not measured yet.
- Product bugs found by reading, not yet confirmed or fixed: WEB7 zero HRV intervals; WEB8 bridge input errors and mesh load failure reporting; ONODE Client/Manager status enums and setup-wizard DNA; STAR ignite/extinguish state and unknown service start; OGEditorSDK decimal culture, Doom to UDMF thing types, Quake entity positions; Edge sync version conflict after two offline edits and offline grant not sent over the nearby route.

## 2026-12-25 - product bug fixes (Claude)

- Fixed, with tests: WEB7 HRV intervals and overflowing sample values refused; WEB8 bad bridge input is a 400 and a mesh load failure is reported; ONODE Service sends status names, reads the wizard DNA Supervisor section, returns 409 for a service that is not installed; wizard writes the canonical DNA shape; STAR ignite without subscribers and extinguish state.
- Nothing built or run (PC memory fault). CI to verify.
- Open: ONODE ProcessSupervisor sets OASISDNA_PATH for child services, but they read OASIS_DNA_PATH.

## 2026-12-25 - silent failure fixes: ONODE, OGEditorSDK, WEB6 (Claude)

- ONODE: SupervisorClient failures now throw SupervisorException (Manager and STAR CLI show them); child services get OASIS_DNA_PATH (closes the open item above); the setup wizard writes a full DNA from Default/OASIS_DNA.json with a fresh secret and SQLite storage; SaveDNA keeps other root sections.
- OGEditorSDK: failed STAR portal push returns -7 and sidecar append is idempotent; adapter load/detect failures are reported; BUILD player start kept; BUILD/Wolf3D map or warn per entity; UDMF keeps tid/special/args, other targets warn.
- WEB6 Web6ApiIntegrationTests fail with "NOT RUN" when settings are missing. No workflow runs that project against an instance.
- Nothing built or run (PC memory fault). CI to verify.

## 2026-12-25 — first CI results and the batch run (Tess, Claude)

- work/tess-coverage-gaps: Core integration tests and the WEB5 skipped-test job passed. Two test-setup faults fixed on work/tess-reading-fixes (access log service missing from the file upload test host; a wrong type name in StarnetVersionAndEditTests); not yet verified.
- All three unit test coverage shards passed; the merged coverage gate is still queued.
- Temporary batch workflow .github/workflows/tess-batch-tests.yml (project list Scripts/CI/tess-batch-projects.txt) builds and runs the new test projects; delete both before merge. Still queued.
- ONODE release workflow now runs the new Client, Service and Manager tests (not yet run).
- Open: ONODE setup assumes C:\Source\OASIS2 when no root path is set.

## 2026-12-25 — batch parts 0 and 1 (Tess, Claude)

- Product bug (sent to the Tech Lead, not fixed here): STAR cannot save its Omniverse on a fresh store; Core's save preparation cannot rebuild the STAR dimension classes.
- Test faults fixed (unverified): pending count type in the sync integration tests; API harness content root.
- Batch workflow now starts a disposable Mongo replica set and publishes the native editor library. Tests needing live WEB4/WEB5 APIs or a Holochain conductor still report NOT RUN as failures.

## 2026-12-25 — three STAR test failures (Tess, Claude)

- Product: SettingsManager ignored saved preferences when a provider returned them as JSON objects (LocalFile, System.Text.Json carriers), and replaced them on the next save. Now read from every carrier, with a unit test.
- Product: `Interfaces/IHolonDNATemplate.cs` and `ICelestialBodyDNATemplate.cs` were compiled instead of copied to output, so STAR could not ignite from a build or publish.
- Test: the STAR WebAPI harness passed `--urls`, which the host overrides; it now sets `PORT`.
- Not built or run locally (faulty memory); awaiting CI.
### 25 Dec 2026, deleted clans - Tess (Claude)

- A deleted clan was still returned: ClanManager marked it deleted but never checked the mark. Fixed in draft PR 856 (Core branch work/tess-clan-delete), with a test on LocalFile, SQLite and MongoDB.
- Open: the test run (51822830962) is still queued, so nothing is proven; remove the temporary tess-clan-delete.yml before merge.

- 25 Dec, later: ClanDeleteTests passed 3/3 on LocalFile, SQLite and MongoDB (run 51822830962). PR 856 is ready for review; its other checks have not run (queue hold).

### 25 Dec 2026, clan review fixes and push guard - Tess (Claude)

- PR 856: reviewer changes pushed (parent 323224345e, Core fa5b8fefca). Not compiled or run; its test run waits for the release hold to end, then the reviewer gets the SHA and counts.
- Branch-deletion guard for .githooks/pre-push on work/tess-push-guard (a77ca7ebb3), 7/7 local tests. PR not opened; its AGENTS.md rule is only on the branch; branch_cleanup.sh syntax-checked only.
- Batch and coverage runs on the newest commits: still to start after the hold (work/tess-reading-fixes 7f4736831a).

- 25 Dec, later: the branch-deletion guard is draft PR 861. Its AGENTS.md rule is in that PR, not yet on master.

- 25 Dec, run results: the clan delete test did not compile (run 51847389438, wrong mode type); fixed at bb14726650 and re-running. Batch part 0 passed; part 1 showed the known failures plus one client test needing a live WEB4, now listed as not run. Coverage, deleted-reads and batch parts 2 and 3 are still queued.

- 26 Dec, coverage failures on PR 738: the gate self-test failed because the job's gate scope leaked into it, and six DynamoDB unit tests lacked transaction support in their controlled client. Both fixed on work/tess-gate-fix (db5916a66d), coverage run 51905919269. The live Blockscout test is handled by PR 668 (stopgap) or 832 (conflicting). Development itself also shows coverage drops (Web7, Web8, Web9 and several providers), still to be investigated.

- 27 Dec: gate self-test and DynamoDB fixes proven (run 51905919269), PR 868. Coverage passed on the fixes branch (run 51891012272), so the WEB7/8/9 and provider drops are answered by its real tests: merged Development in, draft PR 869, coverage re-running (52196737754). PR 856 checks started on 4766823a96. Deleted-reads failed on sign-in setup, fixed and re-running.

- 28 Dec: PR 856 merged. PR 869 updated with Development (0c343bf150) after its coverage failed on a moved JWT middleware import; coverage 52224359682 pending. The 15 skipped STAR API tests now run on a real SQLite store (on PR 869), pending a CI run. Deleted-reads test now reads lists as the owner; not yet re-run.
- 28 Dec, later (Tess (Claude)): the 15 STAR API tests run and pass (16/16, run 52229966600). Three upload tests and the SQLite boot test are fixed (run 52239566310). PR 869 coverage (52276798483, at 9753fb079f) still running. "Deleted records behave the same on every provider": the read test ran (52282266573) and Olly carries the fix and the test. Two shared provider checks, "deleting an account finishes whatever state its detail is in", are in draft PR 881 (47 required per run), not yet built.

- 28 Dec, evening (Tess (Claude)): PR 869 coverage passed (52302342589; 15.39% lines, 16.71% branches) and it has a review with nothing blocking. Node DNA is now created owner-only, the DNA path variable rename is noted, and the nearby transport does not forward offline sessions yet. Manager and nearby tests added to the coverage list; a small run (52333210048) is checking them. 869 waits for PR 842 and work/after-842-live, then one Development merge and a final coverage run.
- 28 Dec: run 52333210048 passed (nearby unit 24/24, integration 5/5, harness PASS, Manager tests 31/31).
