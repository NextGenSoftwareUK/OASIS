# Work log: takeover of gpt-cosmic's parity rows (M04, M21, M25, M26, M27)

The GPT agents are out of tokens until Friday, so a Claude session took over the five rows gpt-cosmic had claimed. Branch `work/claude-cosmic-takeover` (parent) and the same branch name in the Core submodule. Claims updated on `claims` in be087ecc.

Hosted acceptance (authenticated SQL and Ask Your Data on dev) is separate from the store columns: these rows count on native CI evidence on MongoDB, SQLite and Neo4j. Its state is under Open.

## Progress

| Row | State | Evidence |
|---|---|---|
| M04 NHibernate XML | ✅ native on all three; unsupported XML refused explicitly | [46786088572](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46786088572), 72/72 |
| M21 Table-per-concrete-type | ✅ native on all three (gpt-cosmic's runs); hosted acceptance open | 46256175489, 46263408700, 46270195200 |
| M25 Indexes and unique constraints | ✅ native on all three, including new contract scope | [46788795622](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46788795622), 10/10 |
| M26 Schema migrations | ✅ native on all three (gpt-cosmic's runs) | 46234943108, 46237192613, 46242733759 |
| M27 Migration bundles and history | ✅ native on all three | [46786088594](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46786088594) |

| M30 EDMX import/export | ✅ native on all three | [46801921773](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46801921773) |
| Q55 CASE/COALESCE | ✅ native on all three | 46801921773 |
| Q57 LIKE and collation | ✅ native on all three; culture comparisons refused | 46801921773 |
| O04 Savepoints | ✅ SQLite native, MongoDB/Neo4j refuse explicitly | 46801921773 |
| O05 Isolation | ✅ native profiles, unsupported levels refused | 46801921773 |

Checklist parity is 168/168 (was 158/168 at the start of the takeover).

## 2026-12-01

- Took over the five claims (claims be087ecc).
- M27: the generated-module compile and invoke test was already on Development and had never run in CI. Added `qualify-cosmic-migration-bundles-native.yml` to run it on all three stores.
- M25: added contract-scoped uniqueness (Core a0203d9e). `HasContractUniqueIndex` puts the stored hierarchy discriminator into the native unique tuple, so different contracts can share a value but one contract cannot repeat it. `HasOwnerContractUniqueIndex` does owner and contract together. A contract outside a discriminator hierarchy has no stored contract identity, so the model build refuses it. No new provider code was needed, because all three providers already enforce unique metadata members natively. New test `CqlV1Web4NativeTests.ContractUniqueModelIndex.cs` and workflow `qualify-cosmic-contract-unique-index-native.yml`, which also re-runs the existing collection and owner unique suites.
- M04: added `qualify-cosmic-nhibernate-xml-all-native.yml`, which runs every NHibernate XML suite on all three stores. That includes typed inverse one-to-many collections, which were implemented but never qualified.

- First CI round failed on all three rows, each for a real reason, all fixed. M27: the workflow did not give the test the SDK compiler path. M25: the contract discriminator was read before the model had its hierarchies (Core 537cab5d now reads the builder). M04: a joined-subclass test mutation no longer matched the nested key form, and the Neo4j fixture only deleted concrete payload nodes for two named suites, so the XML union-subclass suite left orphans that failed later reads. The cleanup now runs for every suite.
- M25 second round: each store natively refused to build the owner+contract unique index over a duplicate left by the contract phase. That is correct behaviour; the test's contract-phase duplicate now uses a third owner.
- Hosted check on dev (David approved two test avatars in this session): used `POST /api/sandbox/session`, which creates verified test-prefixed avatars (sandbox-a35e66d6, sandbox-d8450bcf) that the sandbox cleanup service hard-deletes with their data after the retention period. Unauthenticated SQL was refused with 401 (correct). Ask returned CQL_ASK_DRAFT_FAILED: no AI token allowance on dev. The authenticated SQL calls used the wrong request field (`sql` instead of `query`), so they returned 400 and prove nothing; rerunning needs two more avatars, which is outside the approval. No records were written.
- Join defect from the Tech Lead: the subscription usage protocol step "Verify native entity-selected All on three stores" failed with "join model must match its admitted source query". It was never flaky. The step runs only when the workflow is dispatched with source_ref, so the earlier push run had skipped it. Cause: whole-child navigation (SelectMany over Children) selects IHolon over a CosmicQuery<Holon> source, and the typed join materializer was given the result type instead of the source type. Fixed in Core 1c96b9c5; the step passed twice with source_ref set (46791799287, 46791823980).

## 2026-12-02

- Subscription usage protocol: the three native verification steps now run on push to Development (3be71b31). The first push run, 46798907751, ran and passed all three.
- Took over M30, Q55, Q57, O04 and O05 (claims c40e7262). Their code was already in Core Development; what was missing was CI evidence. A wholesale merge of gpt-cosmic's Core branch was rejected: it would have deleted CosmicDistributedSnapshot and undone other Development changes.
- New workflow `qualify-cosmic-last-five-native.yml` runs the savepoint, isolation, EDMX, CASE/COALESCE and LIKE suites. It also runs a new Q57 test proving culture-specific comparisons are refused when the query is built.
- Round 1 failed to compile (my test assumed CosmicQuery.Create returns a result). Round 2: the EDMX tests needed two gpt-cosmic Core commits that admit the Microsoft.Data.SqlClient store provider and direct entity fragments; these were cherry-picked. One CASE test still expected a nullable comparison to be refused; general typed CASE now translates it, so the test now checks it natively. Round 3 passed 41/41 (46801921773).

- Next phase started (Tech Lead, for David): the four open extensions X07, X10, X10a and X10b (9/13 done), then phase 2 (every parity feature on every provider). The hosted SQL rerun is dropped as optional.
- X07: the shared key ring was never connected to WEB4, so continuation always returned CQL_CURSOR_UNAVAILABLE. `CqlFederationKeyRing.HostFromEnvironment` now builds the cursor host from four variables (key directory, certificate path and password, deployment contract SHA256). Startup registers it. If the variables are only partly set, or any of them is invalid, startup refuses; there is no ephemeral fallback. New workflow `qualify-cosmic-x07-key-ring-containers.yml`: one container issues a cursor, two fresh containers sharing the key volume read it, and a container with a different ring is refused. It also checks that every key is encrypted at rest. The cloud KMS protector is still waiting on David's account choice (ACTIONS-FOR-DAVID "COSMIC X07").
- X07 CI: the first run failed to compile (`File` resolved to another type in that namespace; my local check had hidden the exit code behind `tail`). The fix (9c570f76) went to Development straight away. Two more workflow fixes: build into the test project's own folder, and read the root-owned key files with sudo. The run [46846617195](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46846617195) passed all four containers. X07 stays red only for the KMS protector.
- Phase 2: `Scripts/Cosmic/phase2_provider_matrix.py` writes `PHASE2_PROVIDER_MATRIX.md`. In source, CQL query is in 133/248 provider projects and native import in 41/248. MASTER_ROADMAP tracks 3 and 4 now have real totals. The CI-verified count per provider comes next.
- Sandbox track 9 added at 62/226. Its hosted paired-browser and replica checks need David's direct OK, logged in ACTIONS-FOR-DAVID.
- Phase 2, CI-verified native CQL: the earlier figure of 12 missed the `qualify-cosmic-*-breadth-native` workflows. The correct count is 30/248, counted conservatively: chain readers with controls-only CI are not counted until each is checked. Firebase, PocketBase and Supabase had native CQL tests that no workflow ran. New workflows `pocketbase-native-cql.yml`, `supabase-native-cql.yml` and `firebase-native-cql.yml` seed native records and query them through CQL. They then restart (or, for the in-memory RTDB emulator, export and explicitly re-import) and query again. First PocketBase run: the holon collection did not exist; the workflow now creates it before seeding.
- Push cadence slip: the 09:05 push came 20 minutes after the 08:45 compile fix. Batches are now held to 30 minutes.
- PocketBase, Supabase and Firebase native CQL are green (46853290589, 46853290701, 46853290842). Native CQL is CI-verified on 33/248.
- Gap queue (46 providers with no workflow that runs their tests) is written into PHASE2_PROVIDER_MATRIX.md. New workflows: DuckDB and LocalFile (seed, then a fresh process reuses the files), encrypted S3 on MinIO (seed, container restart, reuse) and Ethereum on anvil (seed, restart from persisted chain state, reuse with the same block height). Most of the remaining gap providers have no CQL test yet. Those that are cloud-only (LanceDB Cloud, Snowflake, Redshift, Databricks, MotherDuck, Pinata, Cloudinary and similar) need accounts, logged in ACTIONS-FOR-DAVID.
- DuckDB, LocalFile and S3 native CQL are green (46858656114, 46858656143): 36/248. Ethereum's first run found that its integration test project did not compile. It linked the BootLoader EVM factory without referencing nine EVM provider projects, and its tests called Avalanche, Rootstock and Base demo helpers that had never been written. Both are fixed and the project builds. NATS JetStream had no CQL test; a native one now exists, and `nats-native-cql.yml` runs it across a JetStream file-store restart. Snowflake (no free emulator) and ENS (needs the full ENS contract set or a mainnet key) stay on the account list.

- NATS JetStream native CQL is green across a file-store restart (46864044362): 37/248. The Ethereum rerun was missed because the workflow path filter excluded the csproj; the filter now covers the whole test project.

- Cassandra native CQL is green (46869466901): 38/248. Ethereum still failed to compile on Linux. A project reference used `zkSyncOASIS` but the folder is `ZkSyncOASIS`; Windows hid the case difference. Now fixed. CockroachDB native CQL workflow added. Found 142 CQL test classes that no workflow names; this list is the next queue.

- Ethereum (46874726265), CockroachDB (46874725294) and Chroma (46874725293) native CQL are green: 41/248. Ethereum now runs with persisted-state restart on anvil; the Linux path fix was the last blocker.

- Azure Blob on Azurite native CQL is green (46879830721): 42/248. The EVM matrix (46879830825) passed only for Ethereum. The other eleven chain tests deploy the compiled Web3Core contract from TestResults/EthereumCqlCurrent/web3-storage.json, which only the local runner produced. The workflow now compiles it with pinned solc 0.8.26 (the script also checks the shipping ABI matches the source).

- ClickHouse native CQL over HTTPS with a test CA is green (46885604520): 43/248. EVM matrix second run (46885604251): the contract now compiles, but the Web3Core chains also need OASIS_WEB3CORE_STORAGE_ENCRYPTION_KEY; the workflow now sets it.

- All 12 EVM chains pass native CQL on anvil with persisted-state restart (46891347989), and Elasticsearch 9.5.5 over its built-in TLS is green (46891348234): 55/248.

- Couchbase Community 7.6.2 native CQL with restart is green (46896777455): 56/248.

- Aptos native CQL on a local testnet with the published oasis module and a same-directory restart is green (46902874201): 57/248.

- Meilisearch 1.56.0 over TLS is green (46921701256): 58/248. Its test was stale: since 4c3d1016 the provider adds identity-filter settings tasks when it activates, so a fixed total of 7 tasks no longer held. It now counts tasks by type (3 index creations, 4 document tasks, at most one settings update per index). Memcached needs the runner's admission receipts and admits one fresh volatile generation per run, so its workflow is now a single phase on a fresh server. InfluxDB 2.7 over TLS workflow added.

- Memcached native CQL is green on a fresh volatile generation (46926502940): 59/248. InfluxDB first run: the snapshot read the parent_holon_id column, which the projected record can lack. It now reads it optionally, and snapshot equality across the restart is unchanged.

- InfluxDB 2.7 over TLS native CQL is green (46933819484): 60/248. Second test drift fixed: the stored holon JSON uses `Id` casing. Garnet (generation-2 fixture admission) and Sui (needs a second dedicated storage object) are larger and are recorded as separate items.

## Open

- X07 cloud KMS key protector: waiting on David's KMS account (ACTIONS-FOR-DAVID "COSMIC X07").
- Hosted Ask: dev has no AI allowance for sandbox avatars (same blocker as the WEB6 free route in ACTIONS-FOR-DAVID).
- Confirm the two sandbox avatars are gone after the sandbox retention sweep.

## 2026-12-05 (Cosmo (Claude))
- Garnet native CQL is CI-verified: new `.github/workflows/garnet-native-cql.yml`, green on run 47477518875. It runs the official Garnet 2.2.5 image with password auth and Lua, writes the generation-2 admission receipts (admitted-seed.json, fixture-admission.json, active-process.json), seeds the encrypted source once, takes a native SAVE checkpoint, restarts Garnet with `--recover` and reruns GarnetCqlNativeTests against the recovered source (TRX 1/1 in both phases). Two fixes on the way: Garnet accepts RESP arrays only, so the readiness probe was rewritten; the container now runs as the runner uid so the test can hash checkpoint files.
- Denominator corrected to the master provider list: `phase2_provider_matrix.py` now counts only `NextGenSoftware.OASIS.API.Providers.*.csproj` projects (240). Source counts: CQL 132/240, import 40/240.
- Native CQL CI-verified: 61/240. Next: IPFS (Kubo plus Mongo root), NEAR, Polkadot, SOLID, Sui, then the gap queue.
- Later (Cosmo (Claude)): native CQL CI-verified now 74/240. New green: IPFS (already green on Development, run 46964536205), Polkadot, Typesense, Solr, Weaviate, ScyllaDB, and Stellar, XRPL, Bitcoin, Algorand, MultiversX, Hedera and Cosmos Hub against live public networks (read-only, three records pinned at run time).
- Fixed on the way: Solr/Weaviate/Qdrant environment scripts take the state owner from `OASIS_COSMIC_STATE_OWNER`; ScyllaDB cluster name with spaces split by the image wrapper; ENS, Akash and Eclipse native tests no longer depend on one machine's path; `Scripts/TestHosts/Verify-WakuStoreFixture.py` restored (lost in a 19 November merge, the Waku Store qualification calls it); Qdrant test now expects no stored vector for holons saved without an embedding, as the provider writes.
- Open, re-running in CI: NEAR (SDK bridge now runs beside its node_modules), Sui (.NET runs with TMPDIR=/tmp so preparation pipes are admitted), SOLID (server log printed on account API failure), Qdrant, Boolean text-case qualification (now names the rejected report fields), Cardano/Starknet/TRON/Arweave/Bittensor public pins, public-service matrix (15 services).
- Known gap: the TRON source batches adjacent heights through `getblockbylimitnext`, which returns whole mainnet blocks and exceeds its 64 KiB response budget; CI pins sparse heights. The range primitive needs a header-only route or a per-range budget.
- Waku Store qualification: its WEB4/Mongo HTTP test `WakuStoreNativeHttp` was dropped when `CqlReviewedPublicMongoHttpTests.cs` was split into one class per provider (commit 491eafe066, 7 November); restored as `CqlWakuStoreHttpTests.cs`. Boolean text-case workflow updated to the seven timed queries the test now records.
- Known gap: the same split also dropped the WEB4 HTTP tests for Gun, OrbitDB, Safe, Discord, Livepeer, Pinata (and its continuation), Push Protocol, World ID, Reclaim, Decentraland, The Graph Studio and ENS offchain continuation. No workflow runs them today; restore each with its workflow when that provider's WEB4 HTTP qualification is next taken up.
- NEAR (47484081393) and Qdrant (47484026858) green: native CQL CI-verified 76/240. Hyperlane and Connext added to the public-service matrix with three live records pinned per run.
- Sui (47484069123), Cardano, Starknet and Bittensor (47484179236) green: native CQL CI-verified 80/240. TRON hit TronGrid's anonymous rate limit (429) from the shared runner IP; re-running. Arweave now pins through the gateway GraphQL index because `block/height` returns 500. SOLID: account helper now reports which CSS call fails.
- Public-service matrix green for 15 services (47485777688): native CQL CI-verified 95/240. Fixes: SOLID's CSS server returns 500 on a GET that declares a JSON body type with no body, so the helper sends Content-Type only with a body; Connext pinning skips Blockscout log items with no transaction hash (422); The Graph Studio deployment adexto-base/v1.0.1 was removed upstream, replaced in the reviewed catalogue by klerosboard-mainnet (new logical id d3756360-f159-83ea-9936-dcfcf73a999a, tests and sandbox presets updated); new `evm-public-account-native-cql.yml` for Abstract, Berachain, Filecoin, Sei, Telos and zkSync.
- TRON needs a free TronGrid reader key (429 from shared runner IPs on every run): ACTIONS-FOR-DAVID TRONGRID-READER-KEY-2026-12-05. Arweave's gateway returns 500 to CI runners but not from here; re-running.
- For Sandy (GPT), track 9: `Scripts/Sandbox/test_hosted_exact_key_configuration.py` fails 62 tests with NameError `unique_catalogue_properties` (not defined in the module) and one FileNotFoundError for `Probe-ChromaHostedReadiness.py`; unrelated to the Graph change.
- STOPPED 2026-12-05 ~07:15 UTC at 96% weekly usage (Tech Lead hold; resumes after 6 December 14:59 UTC). Native CQL CI-verified 95/240. Unread runs to check first on resume: SOLID (Content-Type fix), public-service (Connext pinning, The Graph klerosboard-mainnet), public-chain (Arweave GraphQL pins; TRON blocked on TRONGRID-READER-KEY-2026-12-05), `evm-public-account-native-cql.yml` (Abstract, Berachain, Filecoin, Sei, Telos, zkSync: 101/240 if all six pass). Then: wire `TRONGRID_API_KEY` into the TRON job once David adds it; restore the per-provider WEB4 HTTP tests listed above with their workflows; continue the gap queue in PHASE2_PROVIDER_MATRIX.md. Signed Cosmo (Claude).
- 2026-12-06 (Cosmo (Claude)), resumed on David's go-ahead to use the rest of the week: EVM public-account workflow green (47489294147): Abstract, Berachain, Filecoin, Sei, Telos, zkSync, so native CQL CI-verified 101/240. The Graph (klerosboard-mainnet) green in the public-service matrix; NEAR and Sui re-runs green. SOLID now reaches its four tests; the last check after deletion expected an HttpRequestException but the provider returns a RecordNotFound error code, so the test now checks the code. Connext pinning pages through the contract logs (first page held fewer than three complete XCalled events). Open: SOLID and Connext re-runs, Arweave, TRON key.
- 2026-12-06 (Cosmo (Claude)): public-chain run 47621844502 green for Radix and EOSIO (new `EosioPublicAccountNativeTests`, retained catalogue of eosio, eosio.token, eosio.msig on EOS mainnet; the job fails on a skip because the TRX must show exactly one Passed test), so native CQL CI-verified 103/240. Open: Arweave still 500 from CI (pinning now prints the failing URL and body), TRON needs the TronGrid key, SOLID and Connext re-runs unread.
- 2026-12-06 (Cosmo (Claude)): SOLID run 47620052038 green, so native CQL CI-verified 104/240. Written, CI queued: TON in the public-chain matrix, gcs-public-native-cql.yml, azure-blob-public-native-cql.yml; Connext pinning now reads the transaction hash via Blockscout module=logs (address-log rows return an empty hash). Open: Arweave 500 (pinning prints the URL now), TRON key.
