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
- 2026-12-06 (Cosmo (Claude)): TON (public-chain run 47626375469), Google Cloud Storage (47626410972) and Azure Blob (47626583943) green, so native CQL CI-verified 107/240. Arweave: https://arweave.net/info itself answers HTTP 500 to GitHub runner IPs and the source only accepts that host, so it is blocked by the gateway, not by our code; retry later. LayerZero v1 and Connext runs still queued.
- 2026-12-06 (Cosmo (Claude)): LayerZero v1 (run 47626759173) and Connext (public-service run 47626529802) green, so native CQL CI-verified 109/240. Development 2cd34c46d6 and master 80bb3a692a carry the 107/240 batch; this entry follows.
- 2026-12-06 (Cosmo (Claude)): new native CQL tests written and passing locally against live public endpoints (Core submodule initialised here for local builds): Espresso, Ritual (new RitualOASIS.UnitTests project, added to The OASIS.sln), Axelar, EigenLayer; Fhenix written (its public RPC answered 429 locally). All five are in the public-chain matrix (run 47665926599 queued, commit c0cb76b7a7); counts stay 109/240 until CI is green.
- 2026-12-06 (Cosmo (Claude)): more native CQL tests written, each passing locally against live public endpoints, all in the public-chain matrix (run for 71ee322b18 queued): deBridge (order ids from the DLN stats API), ChainLink (three USD price feeds; xUnit; RPC https://eth-mainnet.public.blastapi.io/ because publicnode prunes the genesis block the source checks), EAS (three live attestations from easscan, authoritative-record CQL). Skipped for now: Synapse (explorer API down), Wormhole (needs VAA body fingerprints), ProofOfHumanity (probe plus registry deployment). Counts stay 109/240 until CI is green.
- 2026-12-06 (Cosmo (Claude)): Blockscout (three Ethereum contracts via eth.blockscout.com/api/v2/) and Wormhole (three recent operations; the pin step hashes each VAA body with SHA-256 as the source requires) native CQL tests pass locally and are in the public-chain matrix (commit e8b8d27caa, run queued). Local build outputs removed afterwards. Counts stay 109/240 until CI is green; if all 10 new chain entries go green the total is 119/240.
- 2026-12-06 (Cosmo (Claude)): public-chain run 47667796368 (commit e8b8d27caa): green for Axelar, Blockscout, ChainLink, deBridge, EAS, EigenLayer, Espresso, Ritual and Wormhole, so native CQL CI-verified 118/240 (109 + 9). Also green again: TON and the older chains. Fhenix fails with HTTP 429 from its built-in public RPCs (eth.drpc.org for chain 1; the source accepts no other endpoint), so it stays uncounted until the rate limit eases or the source takes a configurable RPC. Arweave (gateway 500) and TRON (key) unchanged. Miden added to the matrix (passes locally), EVM account run with Rootstock, Story, Lens, Ronin and Immutable zkEVM still queued. Zcash skipped: its public indexer host is not recorded anywhere in the repo.
- 2026-12-06 (Cosmo (Claude)): EVM public-account run 47669898920 (commit d4f17febe6) green for Rootstock, Story, Lens, Ronin and Immutable zkEVM, so native CQL CI-verified 123/240. Fhenix now takes optional per-chain HTTPS endpoints in its source JSON (CI pins publicnode for mainnet; run pending). BlueSky and Matrix tests and social-public-native-cql.yml pushed (run 47673328576 pending). Flow, Stargate, SignProtocol and Gitcoin Passport are identity-lookup sources: a shared identity walkthrough is next. Miden run pending.
- 2026-12-06 (Cosmo (Claude)): new shared Examples/CosmicCqlDemo/NativeIdentityWalkthrough.cs for sources that only support lookup by identity; written and passing locally against live endpoints: Flow (sealed headers), SignProtocol (also fixed a stale GetHolonsNearMe call that stopped its test project compiling), Stargate (LayerZero Scan messages to TokenMessaging, key-set walkthrough) and Gitcoin Passport (Human Passport contracts on Base, key-set walkthrough). All four are in the public-chain matrix as flow, sign, stargate and gitcoin (latest commit 07f868debc; run pending, not counted). Superseded queued public-chain runs cancelled. CI-verified count stays 123/240 until these runs report.
- 2026-12-06 (Cosmo (Claude)): public-chain run 47674729458 green for Miden, Fhenix and Flow; social-public run 47673328576 green for BlueSky and Matrix: native CQL CI-verified 128/240. Same run: Lit, Gitcoin and Sign failed because their tests read a different env var from the one CI exports, and the Stargate pin found no messages (both fixed); Ritual hit a 429 (already counted). New and passing locally, awaiting CI: LayerZero V2, Lens V2, zkSync SSO, ENS Offchain, ThreeFold, Stacks, plus Stargate, SignProtocol, Gitcoin Passport and Lit.
- 2026-12-06 (Cosmo (Claude)): batch merged to Development 1d8fec7e50 and docs to master 2f61696176. qualify-cql-public-catalogues.yml had been failing only on a stale expected count (13, now 15): fixed and dispatched with solana_native to verify Solana (not counted until green). Public-chain run for 3bf425c17a pending.
- 2026-12-06 (Cosmo (Claude)): eight more identity-lookup native CQL tests written and passing locally against live public endpoints, in the new identity-public-native-cql.yml: Chainlink Functions, Sui zkLogin, zkPass, Livepeer, Reclaim, Safe, World ID, Push Protocol (not counted until CI is green). Still open: OpenVINO and Oracle Object Storage identity sources need a configured server or bucket; Zcash, Self Protocol, Cloudflare D1, Tenderly, Synapse, Proof of Humanity.
- 2026-12-06 (Cosmo (Claude)): Alchemy, Cloudinary, Discord, Pinata, Self Protocol (identity workflow, now 13 jobs) and Tenderly (public-chain) written and passing locally; all keyless. Account-blocked providers grouped in ACTIONS-FOR-DAVID (COSMIC-NATIVE-CQL-ACCOUNTS-2026-12-06). Runs 47728665750, identity and Solana still queued/in progress at last check; count stays 128/240.
- 2026-12-06 (Cosmo (Claude)): STOPPED for the PC restart (memory test). Everything is committed and pushed; no local build or temp worktree is running. State: native CQL CI-verified 128/240; 25 written and awaiting CI (identity-public-native-cql.yml 13 jobs, public-chain-native-cql.yml, qualify-cql-public-catalogues.yml run 47728810062 for Solana; public-chain run 47728665750 plus the newer one for e2880d50f9). Resume: check those runs once, fix reds, count greens in MASTER_ROADMAP row 3 and summary, PHASE2_PROVIDER_MATRIX header and this log; then Zcash, Synapse, Proof of Humanity, OpenVINO, Cloudflare D1, Arweave. No local builds until the Tech Lead says.
- 2026-12-06 (Cosmo (Claude)): resumed after the PC restart. Identity run 47729714990 green on all 13 (Chainlink Functions, Sui zkLogin, zkPass, Livepeer, Reclaim, Safe, World ID, Push, Alchemy, Cloudinary, Discord, Pinata, Self Protocol); public-chain run 47728665750 green for LayerZero V2, Lens V2, zkSync SSO, ENS Offchain, ThreeFold, Stacks, Stargate, SignProtocol and Lit: native CQL CI-verified 150/240. Gitcoin hit a 429 from mainnet.base.org (failed jobs rerun). Solana workflow was blocked by two stale Moralis burn tests (burn became real on 5 December): updated, dispatched again.
- 2026-12-06 (Cosmo (Claude)): Proof of Humanity native CQL written and passing locally (identity workflow, 14th job; not counted until CI). Pending CI: Proof of Humanity, Solana (run 47734875737), Gitcoin rerun (47728665750), Tenderly (public-chain). Remaining with a query source: Zcash (no indexer host recorded), Synapse (explorer down), OpenVINO and Cloudflare D1 (need an owned sandbox job in CI), Arweave and TRON, and the account-only group. The other uncounted providers need a query source written first; new provider code ships with unit tests.
- 2026-12-06 (Cosmo (Claude)): OpenVINO already has qualify-openvino-query.yml (real owned model server + CQL case) whose last runs were cancelled: dispatched. Not counted until green.
- 2026-12-06 (Cosmo (Claude)): Solana (run 47734875737) and Tenderly (47729845222) green: native CQL CI-verified 152/240. Gitcoin failed again on the official Base RPC's rate limit; its source now also accepts base.gateway.tenderly.co (chain and bytecode are still verified), with host unit tests; CI pins that host.


## 2026-12-06: count corrected to 149/240, and the remaining 91 sorted - Cosmo (Claude)

The 152/240 reported earlier was wrong: a few providers were counted twice. A name-by-name reconciliation against green
workflows gives **149/240** (it includes OpenVINO, and Waku, whose `qualify-waku-store-native.yml` was green but uncounted).

| Group | Count | Providers |
|---|---|---|
| A: container, emulator or local node in CI | 42 | Aztec, Ceramic, Web3Core, AWSS3, Appwrite, CloudflareD1, Cloudflare, Convex, Neon, Turso, Upstash, HoloOASIS.Desktop, HoloOASIS.Edge, HoloOASIS.Unity, Scuttlebutt, Tableland, XMTP, Dapr, GUN, ONION-Protocol, OrbitDB, PLAN, Temporal, Urbit, Nostr, BigQuery, DenoDeploy, Druid, EdgeSQLite, Fastly, LanceDB, Marqo, Milvus, MinIO, Neo4jOASIS.Aura, Neo4jOASIS2, NetlifyBlobs, Pinecone, Pinot, Tigris, VercelKV, Zilliz |
| B: keyless public endpoint | 15 | Basechain, GelatoNetwork, Synapse, Decentraland, ReadyPlayerMe, ProofOfHumanity, GitcoinPassport, Goldsky, Pimlico, Biconomy, Farcaster, Arweave, ActivityPub, Zcash, OrionProtocol |
| C: needs an account | 24 | Moralis, MoralisStreams, TRON, OracleObjectStorage, PrivyServerWallets, Privy, GoogleMaps, HEREMaps, Mapbox, NianticLightship, WRLD3D, Ankr, Covalent, DuneAnalytics, Infura, Nansen, QuickNode, Telegram, ZeroDev, Algolia, Databricks, MotherDuck, Redshift, Snowflake |
| D: dead or retired (Atlas confirming; Zapper and Galadriel already retiring) | 10 | Galadriel, Zapper, ProviderName, Fauna, Reservoir, Polybase, Cargo, OpenZeppelinDefender, Loom, Xata |

Most A providers already have an `ICosmicQueryStorageProvider`; what they lack is a CI job against a real engine, not a
query source. No source was found yet for EdgeSQLite, GUN, Neon, OrbitDB, PLAN, Tigris, VercelKV, XMTP or Aztec.

Started, counted only when green: LanceDB, Milvus and Pinecone (`storage-native-cql.yml`, shared save-then-query check),
ActivityPub (`social-public-native-cql.yml`). ProofOfHumanity and GitcoinPassport are waiting on queued runs.
Also fixed: the Self Protocol qualification (red) and BlockStack storage workflows ran the live test in their offline step.

Verified names (so the count can be rebuilt): BittensorOASIS, RitualOASIS, AbstractOASIS, AlgorandOASIS, AptosOASIS, ArbitrumOASIS, AvalancheOASIS, AxelarOASIS, BNBChainOASIS, BaseOASIS, BerachainOASIS, BitcoinOASIS, BlockStackOASIS, CardanoOASIS, ChainLinkOASIS, ChainflipOASIS, ChainlinkFunctionsOASIS, ConnextOASIS, CosmosBlockChainOASIS, EOSIOOASIS, EigenLayerOASIS, ElrondOASIS, EspressoSystemsOASIS, EthereumOASIS, FantomOASIS, FhenixOASIS, FilecoinOASIS, FlowOASIS, HashgraphOASIS, HyperlaneOASIS, ImmutableZkEVMOASIS, LayerZeroV2OASIS, LineaOASIS, MidenOASIS, MonadOASIS, NEAROASIS, OptimismOASIS, PolkadotOASIS, PolygonOASIS, RadixOASIS, RoninOASIS, RootstockOASIS, SOLANAOASIS, ScrollOASIS, SeiOASIS, StargateOASIS, StarknetOASIS, StellarOASIS, SuiOASIS, TONOASIS, TelosOASIS, WormholeOASIS, XRPLOASIS, ZkSyncOASIS, deBridgeOASIS, AWSOASIS, AzureCosmosDBOASIS, AzureStorageOASIS, DynamoDBOASIS, FirebaseOASIS, GoogleCloudOASIS, PocketBaseOASIS, SupabaseOASIS, ENSOffchainOASIS, HolonymOASIS, PolygonIDOASIS, SelfProtocolOASIS, zkPassOASIS, GOMapOASIS, MapLibreOASIS, TheSandboxOASIS, AkashOASIS, AlchemyOASIS, BlockscoutOASIS, CelestiaOASIS, CivicOASIS, EASOASIS, ENSOASIS, EclipseOASIS, HoloOASIS, IPFSOASIS, LayerZeroOASIS, LivepeerOASIS, NATSJetStreamOASIS, PinataOASIS, PushProtocolOASIS, ReclaimProtocolOASIS, SOLIDOASIS, SafeOASIS, SignProtocolOASIS, SubqueryOASIS, SuiZkLoginOASIS, TenderlyOASIS, ThreeFoldOASIS, WakuOASIS, ZkSyncSSOOASIS, IntelOpenVINOOASIS, SEEDSOASIS, BlueSkyOASIS, DiscordOASIS, LensOASIS, LensV2OASIS, LitProtocolOASIS, MatrixOASIS, StoryProtocolOASIS, TheGraphOASIS, WorldIDOASIS, ArangoDBOASIS, ArcadeDBOASIS, CassandraOASIS, ChromaOASIS, ClickHouseOASIS, CloudinaryOASIS, CockroachDBOASIS, CouchDBOASIS, CouchbaseOASIS, DragonflyOASIS, DuckDBOASIS, ElasticsearchOASIS, FlyIOOASIS, GarnetOASIS, InfluxDBOASIS, KeyDBOASIS, LitestreamOASIS, LocalFileOASIS, MeilisearchOASIS, MemcachedOASIS, MongoOASIS, Neo4jOASIS, NileOASIS, OpenSearchOASIS, OracleDBOASIS, PgVectorOASIS, PlanetScaleOASIS, PostgreSQLOASIS, PouchDBOASIS, QdrantOASIS, QuestDBOASIS, RavenDBOASIS, RedisOASIS, SQLLiteDBOASIS, SQLServerDBOASIS, ScyllaDBOASIS, SolrOASIS, SurrealDBOASIS, TimescaleDBOASIS, TypesenseOASIS, ValKeyOASIS, WeaviateOASIS.

Update: identity run 47735125642 is green, so ProofOfHumanity is verified: **150/240** (B is now 14, 90 remain).

Atlas confirmed group D (2026-12-06): Fauna, Reservoir, OpenZeppelinDefender, Loom and Basechain are dead (hosts gone or
service retired), Polybase is unreachable, Cargo has no provider project, ProviderName is the template, Zapper and Galadriel
are being removed. David's decision is open for Reservoir, Polybase and Loom/Basechain. Xata is not confirmed dead and moves to C.
Groups of the 90 remaining are now: A 42, B 13, C 25, D 10.

## 2026-12-06: why 152 became 150, and the first group A batch - Cosmo (Claude)

The net change of -2 is six over-counts offset by four additions: 152 - 6 + 4 = 150.
- Over-counted: Self Protocol (counted in the public-service batch to 95, again in the identity batch to 150) and Rootstock
  (counted with the anvil EVM work, again in the EVM public-account batch to 123). The other four cannot be pinned to a
  provider: counts before 61 were added as batch sizes without a name list. The name list above now prevents this.
- Added: The Graph (green but never counted), OpenVINO, Waku and ProofOfHumanity.

Group A batch: the shared check `NativeStorageCqlConformance` (save three holons, query by identity, then two) now also
takes a provider's separate read-only source. `storage-native-cql.yml` runs it on real engines for LanceDB, Milvus,
Pinecone, MinIO, AWSS3, Dapr, Scuttlebutt, Marqo and Pinot. All nine build locally; none is counted until CI is green.

## 2026-12-06/07: 151/240 and the second group A batch - Cosmo (Claude)

- Gitcoin Passport green in public-chain run 47729925078: **151/240**. That run's only failures are the known TRON (key),
  Arweave (gateway 500 to runners) and Ritual (429 from its one public RPC).
- `storage-native-cql.yml` now covers 20 providers: the first nine plus Turso, Neo4jOASIS2, Neo4jOASIS.Aura, VercelKV,
  Upstash, Tigris (against an S3 server), GUN and OrbitDB. None is counted until its job is green.
- VercelKV, Tigris, GUN and OrbitDB had no query source. The key-value provider base now has
  `ExecutePublicIdentityQueryAsync` (unit tests `PublicIdentityQueryTests`, 3/3) and each implements the CQL interface.
- Regrouped: Zilliz is C (its query source only accepts a managed Zilliz Cloud host). BigQuery stays in A but blocked: the
  emulator rejects the provider's MERGE save. Remaining 89: A 41, B 12, C 26, D 10.

- Neon (against PostgreSQL) and Druid added to `storage-native-cql.yml` (22 providers); not counted until green.

- Decentraland native CQL passes locally against the live public catalyst and joins `identity-public-native-cql.yml`; not counted until CI is green. Local Docker was not running, so the 22 storage jobs rest on CI, whose queue is backed up.
## 2026-12-06 (later): correction and next group A batch - Cosmo (Claude)

- Correction: the storage native CQL matrix has **19** providers, not the 22 reported above (and the second batch made it 17, not 20). No count was affected: nothing from that matrix is counted until it is green.
- Added native CQL for 8 more group A providers inside their existing real-engine jobs: Appwrite, Tableland, Ceramic, Urbit, ONION and Fastly (popular-providers-native-storage), Aztec (aztec-native-storage) and Convex (convex-native-storage). All 8 test projects compile locally; none is counted until CI is green (still 151/240).
- Open in group A: Cloudflare, CloudflareD1, DenoDeploy, NetlifyBlobs and the rest of the list above; then group B.
- DenoDeploy and NetlifyBlobs added to their real-runtime runners (10 providers added this session, all awaiting CI; still 151/240). Open group A: Cloudflare, CloudflareD1, Temporal, XMTP, PLAN, EdgeSQLite, Web3Core, BigQuery (emulator rejects MERGE), HoloOASIS Desktop/Edge/Unity, Nostr (needs published events); then group B.

## 2026-12-06: duplicate check and group B sources - Cosmo (Claude)

- `NATIVE_CQL_VERIFIED.txt` (151 names) is now the list behind the count; `Scripts/check_cosmic_verified.py` fails CI if a name repeats, has no provider project, or the headline count differs (4 unit tests).
- Shared `PublicRecordQuerySource` (read-only identity lookup over a keyless HTTPS API) with Pimlico (entry points by chain), Biconomy (MEE node chains) and Farcaster (profiles by FID). Offline tests and a live three-then-two test pass locally for all three; added to `identity-public-native-cql.yml`. Not counted until CI is green.
- Group B that cannot be done keylessly (checked 2026-12-06): api.gelato.digital, readyplayer.me and api.readyplayer.me do not resolve; trade.orionprotocol.io returns 521. Goldsky's community block subgraphs are retired and throttled, so it needs a deployment of our own.
- ENSOffchain went red on HTTP 429 from the shared runner; it passes locally and the job was re-run.
- Open: Pimlico's older `Live_configured_pimlico_rpc_activates` unit test needs PIMLICO_API_KEY.
- Zcash: live three-then-two public block test through api.zecblock.com passes locally; added to `public-chain-native-cql.yml`. Synapse's API answers again but no recent RFQ transaction ids were found to pin.
- Removed the keyed live test from the Pimlico unit project (the integration test covers it): 11/11 unit tests pass. Handover refreshed; Fhenix `endpoints` key documented.
- Social run 47738772846 is green, so ActivityPub is verified: **152/240**.

## 2026-12-06: group B result, duplicate runs, local engine runs and the master deletion - Cosmo (Claude)

- Group B sources with unit and live tests: Pimlico, Biconomy, Farcaster, Zcash, Goldsky (public Delphi subgraph), Decentraland; ActivityPub is verified.
- Group B blocked, by name: **GelatoNetwork** needs a reachable host (api.gelato.digital and relay.gelato.cloud do not resolve); **ReadyPlayerMe** needs a host (readyplayer.me does not resolve); **OrionProtocol** needs a host (trade.orionprotocol.io returns 521); **Synapse** needs three real RFQ transaction ids; **Arweave** needs a gateway that answers GitHub runners.
- Cancelled 11 of my duplicate or superseded CI runs; while CI is backed up I push to Development only. Re-dispatching or merging my matrices would not reduce the job count and would lose their place in the queue.
- My master commit 4d2178fba4 deleted 2,739 Docs files (`git add Docs` in a worktree holding only the edited files); the Tech Lead restored them in 52756e7083. Docs pushes now go through `Scripts/push_checked.py`, which refuses unnamed files and deletions (3 tests).
- Local engine runs (throwaway labelled containers): Tigris passes; MinIO and AWSS3 failed because their tests left the SDK retry on (`MaxErrorRetry=0` required), fixed.

### 2026-12-06: Cloudflare D1 and Workers KV native CQL, S3 test fix (Cosmo (Claude))

- Added native CQL and live tests for CloudflareD1OASIS (d1-native-storage workflow) and CloudflareOASIS Workers KV (cloudflare-workers-kv-native-data workflow). Both build locally; not counted until CI is green.
- MinIO and AWSS3 tests failed locally with "S3 storage requires MaxErrorRetry=0"; fixed. Not rerun: Docker Desktop stopped responding, so CI is the evidence. The Neo4j2 and Neo4jAura local runs did not finish for the same reason.
- Of the unverified providers, the rest need an account, are dead, or are blocked by name (above); no further keyless one is open.
- Added Scripts/push_checked.py (and tests), which refuses a push that changes unnamed files or deletes files.

### 2026-12-06: Algolia, Ankr and QuickNode native CQL (Cosmo (Claude))

- AlgoliaOASIS: native CQL over its holon index. Fixed a real defect found there: writes ignored HTTP failures and indexing tasks, and reads treated errors as "not found". Unit tests 7/7 locally. The live test needs an Algolia application and key (see ACTIONS-FOR-DAVID); not counted.
- AnkrOASIS and QuickNodeOASIS: native CQL over the records ConfigureEvm stores on chain; evm-native-storage now runs the CQL suite for both against its local chain (no account needed). Builds locally; counted only when that run is green.

### 2026-12-07: Infura on the shared EVM storage with native CQL (Cosmo (Claude))

- InfuraOASIS gained ConfigureEvm (as Ankr and QuickNode have): storage and native CQL run on the OASIS storage contract through Infura's JSON-RPC. Added to evm-native-storage, which needs no account. Builds locally; counted only when that run is green. Without ConfigureEvm behaviour is unchanged.

### 2026-12-07: 171/240 native CQL CI-verified (Cosmo (Claude))

- Green: 15 jobs of storage-native-cql run 47741417671 (Neo4j2, Neo4jAura, Milvus, Scuttlebutt, OrbitDB, Pinecone, Pinot, Tigris, LanceDB, Neon, Druid, Marqo, Dapr, GUN, Turso), DenoDeploy, NetlifyBlobs, Convex and Aztec.
- Red in that run: MinIO and AWSS3 (fixed earlier, rerun queued); Upstash and VercelKV waited on a /ping route serverless-redis-http does not have (fixed now).
- check_cosmic_verified.py now keeps the full project name, so Neo4jOASIS.Aura counts separately from Neo4jOASIS.

### 2026-12-07: the 69 remaining, and Holo, Temporal and Web3Core tests (Cosmo (Claude))

- Split in NATIVE_CQL_REMAINING.md: 27 written and waiting for CI, 24 need an account or key, 14 retired or unreachable, 4 other.
- Written this turn: Temporal workflow-history CQL source, CQL runs on the Holo Desktop and Unity conductor tests and for Web3Core on the EVM chain. All build locally; counted only when green.
- Synapse: no FastBridge events found in recent blocks on Arbitrum or Base at the two addresses tried, so it still needs real transaction ids.

### 2026-12-07: open defects in on-demand HoloOASIS (Cosmo (Claude), from code reading for the HoloNET sandbox session)

- OPEN: the CQL Playground (Web4Site cql-playground.js) aborts a query after 15 to 35 s and never reads sidecar status, so a HoloOASIS first start (about 115 s on dev) shows as a timeout. Fix once the sandbox session lands the new status fields.
- OPEN: replication delivery and sandbox cleanup use an activated HoloOASIS without a lease, and ActivateReadSourceAsync can cancel a half-done start. Sent to the HoloNET sandbox session, which is changing that code.

### 2026-12-07: X10 runner limits and tooling repairs (Cosmo (Claude))

- Added routing-v3 cohort and enforced call limits to the three X10 runners, with tests. Nothing hosted was run.
- Fixed in Scripts/Sandbox: undefined unique_catalogue_properties, unbound `error` in reviewed_exact_key_source, stale session-credential test token (Dapr 3/3, credentials 9/9 now pass).
- OPEN: test_hosted_exact_key_configuration still fails: Probe-ChromaHostedReadiness.py was lost in merge 7b3c52e29a and several candidate validations no longer raise.
- X10a and X10b recorded as not built.

## 2026-12-07 - X10 write trace - Cosmo (Claude)

- Done: static trace of every server-side write the X10 runners cause; exact scope added to ACTIONS-FOR-DAVID. Nothing hosted was run.
- OPEN (inferred, not reproduced): SandboxAvatarCleanup deletes the avatar from MongoDB first, so a later SQLite or Neo4j failure probably orphans those copies; it also never purges Cosmic* replication rows.
- OPEN: test_hosted_exact_key_configuration still fails (Probe-ChromaHostedReadiness.py lost in merge 7b3c52e29a, plus validation cases).

## 2026-12-07 - X10 hold work - Cosmo (Claude)

- Fixed (failing test first): a demo avatar copy left in SQLite or Neo4j after a part-way failure is now found and removed; the primary copy is deleted last. Core Development a8d06af006.
- Added DELETE api/sandbox/session and Scripts/Sandbox/Cleanup-HostedHyperdriveRouting.py (exact recorded ids only). SDK, MCP catalogue, Postman, gRPC/GraphQL and both sites updated.
- Added .github/workflows/x10-isolated-acceptance.yml (isolated acceptance, not hosted). OPEN until its run is green.
- OPEN: WEB6 Development holds the new MCP catalogue entry but the parent pin is not advanced, because it also holds unpinned API Audit reservation-sizing work.

## 2026-12-07 - CI backlog and hosted tooling tests - Cosmo (Claude)

- Every Development CI run queued since 03:49 UTC; 171/240 unchanged. Docker Desktop not running, so no local fallback.
- OPEN: 8 of 42 test_hosted_exact_key_configuration tests fail. The Chroma probe was dropped by merges of 2026-11-19 and the test also needs reviewed_record_presets, which that script no longer has; six validation cases no longer raise. Needs reconstructing from the merged branches.

## 2026-12-07 - Hosted tooling tests repaired - Cosmo (Claude)

- Fixed: restored the Chroma probe and the tooling code the 19 November merges discarded (from 7b3c52e29a^1); restored the Sign Protocol descriptor review and the probe-record check for Weaviate, Upstash, InfluxDB, Couchbase and ArangoDB. 635/635 Python tooling tests pass locally. No test was deleted.
- Added .github/workflows/sandbox-tooling-tests.yml (Python on Windows, Node on Ubuntu, no hosted calls). OPEN until its first run is green.

## 7 December 2026 - native CQL runs counted and repaired - Cosmo (Claude)

- 177/240. Added Farcaster, Pimlico, Biconomy, Goldsky and Decentraland (run 47751001451) and Cloudflare Workers KV (run 47752244127).
- Fixed, awaiting CI: AWSS3 on MinIO never set COSMIC_AWSS3_NATIVE_URL or made its bucket; D1 soft-deleted its fixtures so the
  independent observation found records; the MinIO storage workflow passed without running MinIONativeCqlTests.
- Nostr had CQL code but no test any workflow ran. Added NostrNativeCqlTests (three signed public notes, then two); passes
  locally against wss://nos.lol/, not counted until the popular-providers job is green. Checked that the other providers
  listed as waiting have a workflow that runs their CQL. Cancelled my superseded queued X10 run 47763136671.
- Run 47744963427 failures: Arweave's public gateway returns HTTP 500 to runners; TRON and ENS off-chain got HTTP 429
  (ENS was already verified). Arweave now has ArweaveNativeCqlTests against the disposable arlocal gateway; builds,
  not yet run in CI.
- 07:50 UTC: my MinIO workflow edit had written a literal backspace into the YAML, so GitHub rejected the file
  (run 47772455450). Fixed; all 494 workflow files now parse.
- Remaining 63 re-split: 23 written and waiting for CI, 2 workable (Synapse, XMTP), 23 need David, 13 retired or
  unreachable without a recorded official source, 2 not storage providers. Basechain was wrongly listed as unreachable:
  it uses the Web3Core store, so the EVM job now runs its CQL (builds, not yet run). TRON's public source also admits the
  PublicNode SolidityNode (never sent a TronGrid key); 35/35 unit tests including the live one pass locally.

## 7 December 2026 - stopped for the PC reboot - Cosmo (Claude)

Resume here (start nothing until the Tech Lead messages):
- 177/240. Nothing uncommitted; Development 7ecdc8d72c, master d57ebc03c2. No local processes or containers of mine.
- Check one run each, then add green providers to NATIVE_CQL_VERIFIED.txt and the two headlines: awss3-minio, d1-native-storage,
  minio-native-storage, popular-providers (Nostr, Arweave and others), evm (47776035597, Basechain), public-chain
  (47776035538, TRON), storage-native-cql, Holo, Temporal, Zcash, x10 isolated (47766462613), sandbox tooling (47766462701).
- Then Synapse (needs real RFQ transaction ids); XMTP storage overlaps Atlas.

## 7 December 2026 (evening) - queued runs counted - Cosmo (Claude)

- 195/240: 18 of the 23 written providers passed their CQL on the real engine or service (AWSS3, CloudflareD1, MinIO,
  Appwrite, Ceramic, ONION-Protocol, Urbit, Fastly, Tableland, Arweave, Web3Core, Basechain, Infura, Ankr, QuickNode,
  TRON, Zcash, Temporal). The EVM job itself failed later on ConnextOASIS storage delete, after those CQL checks passed.
- Not green yet: Upstash, VercelKV, Nostr, HoloOASIS.Desktop, HoloOASIS.Unity.
- Fixed, awaiting CI: VercelKV sent "application/json; charset=utf-8", which the Redis REST server rejects; HoloOASIS
  Desktop and Unity CQL tests never enrolled the reviewed catalogue the provider requires; Nostr's CQL test now has its
  own job instead of running only after the storage suite. Upstash needs the hosted service (writes require a sync token
  no emulator returns), so it left the storage CQL matrix and moves to the account list.
- ACTIONS-FOR-DAVID: the 24 account-only providers are listed with the concrete step, merged into the existing account entries.
- Synapse: real RFQ ids come from /pending-transactions/missing-claim. SynapsePublicNativeTests passes locally (9/9) and
  joined public-chain-native-cql.yml; not counted until CI is green.

## 2026-12-07 - Cosmo (Claude): CI failures after the reboot

- Nostr storage (run 47772452439): not the same cause as the CQL work; the CQL step never ran because the storage step failed first. The collection read after a delete failed once (Nostr storage passed the 7 runs before); the provider's message was not recorded, so the root cause is still open. The two storage modes now use separate Nostr authors (the second mode's failure was only leftovers of the first), and the test prints the provider's errors so the next failure names its cause.
- X10 isolated acceptance (run 47766462613): WEB4 takes its port from `PORT`, so the flow was calling a port nothing served. Workflow fixed.
- Sandbox tooling tests (run 47766462701): the dead proxy also applied to checkout. Now only the test steps get it.
- Public-chain CQL: Arweave `/info` HTTP 500 and Ritual HTTP 429 from public endpoints. The job now makes three spaced attempts (test re-run only on a reported rate limit, never Bittensor).
- Open: all new runs are queued on GitHub; native CQL count stays 195/240 until they pass.
- Nostr storage defect found by reading the backend (not shown to be the CI failure): writes were dated from a per-process counter that ran ahead of the clock, so a later write from another instance could be older than the stored event and be ignored. Each write is now dated after what the relays hold for that key. A two-instance check was added to the storage test; compiles, waiting on CI.
- Cancelled three of my superseded queued runs to shorten the queue.
- HoloOASIS.Desktop native CQL passed on a real conductor (run 47916040850, 4/4 tests on ded220223): 196/240.
- VercelKV (run 47916040937, all storage-native-cql jobs green) and HoloOASIS.Unity (run 47916040869) native CQL passed: 198/240.
- Tess found that no workflow ran the two live Solana public tests (SolanaPublicAccountsNative, SolanaPublicCSharpDemoNative): added a solana job to public-chain-native-cql; waiting on CI.
- XMTP native CQL added (XMTPOASIS.Cql.cs, over Atlas's EVM storage from PR 573) with a check in the EVM storage conformance; builds, waiting on evm-native-storage.
- X10 isolated (run 47917703771) now reaches the CQL isolation check and stopped on CQL_ADMISSION_REQUIRED: the isolated WEB4 now gets the sandbox's zero-price admission profile. Tooling tests (run 47917703821): 633 ran, one module could not import `yaml`; the job installs it. Both waiting on CI.
- Nostr (social run 47935106247, 1/1 passed) and XMTP (EVM storage run 47935642976, 78/78 incl. XMTP async with CQL) native CQL passed: 200/240.
- X10 isolated run 47944541216: WEB4 refused the admission profile without SUBSCRIPTION_USAGE_ENABLED; now set. Tooling tests (run 47944541221) pass.
- Synapse native CQL passed (public-chain run 47935106861; Solana's two live tests passed in the same run): 201/240. Nostr storage run 47935106645: the shared suite passed; only my new two-instance check failed (it saved with children, which the provider refuses) - fixed. In that run Arweave's job failed on the public gateway, and the Dapr, GUN, Marqo, Pinot, OrbitDB, Pinecone and Scuttlebutt storage jobs failed and are being diagnosed.
- X10 isolated run 47978914778 failed to compile WEB4 (Core gitlink had Warp's avatar-name code before its DNA/Common definitions reached Development); Development has both now, so the workflow was dispatched again.
- Nostr storage failure root cause (Tech Lead asked): reproduced on a local nostr-rs-relay container (1 run in 6 failed: "Error loading holons: The operation was canceled"). The relay logged one connection open for 30.0 s with nothing sent: it accepted the connection and never answered. The backend opens a new connection per exchange (about 5,400 in the six runs) and waited 30 s for a reply, then failed. Fix: each relay exchange is tried up to three times on a new connection with a 10 s reply deadline (queries and signed-event publishes are idempotent; refusals, bad signatures and caller cancellation are not retried). After the fix 12 of 12 local runs passed (one took 10 s longer, a retried stall). The container and temp files were removed. CI to confirm on the next popular-providers run.
- X10 isolated run 48016595565: WEB4 now builds and starts, but sandbox/session answers 400 with no code. The acceptance script now prints the server's message so the next run names the cause. Popular providers run 47984094316 passed (Nostr storage green, other storage jobs green). Public-chain run 47980906441: only Arweave failed (public gateway).
- Nostr relay-client contract written down (Docs/Devs/NOSTR_STORAGE_RELAY_CLIENT.md) and covered by NostrRelayClientContractTests: a real WebSocket relay that goes silent (87/87 unit tests pass locally). The reply deadline is now an internal constructor argument so the tests run in under a second.
- Denominator (Tech Lead 2026-12-08): EdgeSQLite and HoloOASIS.Edge are not storage providers, so native CQL is 201/238. The 13 retired or unreachable providers leave once Atlas confirms each (asked); then 201/225. The 24 needing David's accounts stay in ACTIONS-FOR-DAVID, sent to the Tech Lead grouped by service (21 accounts).
