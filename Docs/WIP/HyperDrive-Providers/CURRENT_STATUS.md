# HyperDrive/provider current status

- 2026-12-01 - land: Edge store close waits for running operations (fixes the edge.db cleanup flake); background
  replication no longer starts on-demand sidecars (IPFS) or keeps retrying an unavailable store (Neo4j), warning once;
  the system account id is derived from its email so repeated boot registrations address one record. Local tests: Edge
  store 32, Edge runtime 71, replication barrier 1, identity 1. Not yet verified on dev. Existing duplicate system
  accounts in the dev database still need removing.

## 2026-12-01 - Railway DNA size: DONE for dev; staging waits for the release

Trimmed `OASIS_DNA_JSON` applied to dev WEB4-WEB10 (about 25,000 characters; WEB4 27,205). Dev WEB4 and WEB8 boot on it and
sleep and wake. WEB4 still logs IPFS (127.0.0.1:5001 refused) and Neo4j (host not found) activation errors, as it did
before the trim. Staging runs master, where list settings are still appended on load, so trimming waits for the release;
staging is about 26,000 characters, under the limit. The idle-sleep MongoDB test now runs in its own workflow (run
46606325059): as a skipped test it had been failing "Edge Runtime validation".

## 2026-12-01 - DNA trim tool, and list settings were duplicated on load

`Tools/OasisDnaTrim` shrinks the Railway DNA to fit the limit (dev WEB5 30,861 to 25,012, WEB4 33,046 to 27,205
characters, same loaded settings). Not applied to any environment yet. Building it showed that
`UsageVisibility.DefaultWarningPercents`, `ONET.BootstrapServers` and `Web6.OpenServ.AvailableModels` were appended to
their defaults on load, duplicating entries; they are now replaced.

## 2026-12-01 - OPEN: Railway DNA is at the variable size limit (replaces the correction below)

Railway's API rejects `OASIS_DNA_JSON` above 32,768 characters ("exceeds maximum length of 32768", seen by the Tech Lead
session on 1 December; it saved only after minifying). Dev WEB4 holds 33,046 characters from before, but no tool can write
a value that large again, so the next setting added there can fail to save. Plan (not started): keep in the environment
copy only what differs from the typed C# defaults, with a script that produces it and proves it loads to the same
settings; splitting the value across several variables is the second choice, as the entrypoint must reassemble it.

## 2026-12-01 - CORRECTION: Railway DNA size is not capped at 32,768

Dev WEB4 `OASIS_DNA_JSON` is already 33,046 characters (35,015 bytes) and is saved and running, so the 32,768 limit
reported earlier does not apply to what Railway stores. The 32,767 limit that does bite is the Windows command line, when
the value is set with the Railway CLI from Windows (use the API or dashboard). No trimming work is needed for Railway.

- 2026-12-01 - land: Supabase virtual queries (run 46589397462) and the WEB6 usage protocol repair (run 46589774051, the
  suite passes again; the failures were outdated tests). Open for the WEB6 pricing owner: published pricing is only
  readable under HyperDrive V2, and dev WEB6 DNA has no HyperDriveMode (not checked live).

- 2026-12-01 - land: ArangoDB (run 46583292526) and Turso (run 46583840591) virtual queries.

- 2026-12-01 - land: Couchbase virtual queries (run 46581828758). Idle sleep verified on dev WEB8: after 5 idle minutes it
  logged "pausing background work", and a request woke it (HTTP 200 in 1.1 s) with no MongoDB errors logged. Not yet
  verified: a database-backed request after waking, and Railway itself putting the service to sleep.

## 2026-12-01 - OPEN: Railway DNA is close to the variable size limit

`OASIS_DNA_JSON` is about 30.9K characters against Railway's 32,768 limit, and every new setting adds to it. Past the limit
the variable cannot be saved. Recommended plan (not started): keep in the environment copy only what differs from the typed
C# defaults, with a script that produces and checks the trimmed JSON; splitting it across several variables is the second
choice because the entrypoint would have to reassemble it. Also: idle sleep set on dev and staging WEB4-WEB10.


- 2026-11-30 - land: WEB8 dev boot fix, idle sleep, DynamoDB and Oracle virtual queries. WEB8: SQLite creates its folder
  and an ambiguous system account is no longer registered again. Idle sleep: `ONODE.HostProfile.IdleSleep` (off by
  default) pauses workers and closes MongoDB connections; unit tests include a real local MongoDB; WEB6-WEB10 build.
  Not yet verified on Railway. Virtual queries: DynamoDB run 46559968922, Oracle run 46575632556.
  Usage protocol: scheduled-run test fixed; the suite is still being repaired.

## 2026-11-30 - Virtual mapping queries for MySQL/MariaDB and CouchDB

A saved connection can now back a virtual mapping on PlanetScaleOASIS (MySQL 8.4 and MariaDB 11.4, run 46555391331) and
CouchDBOASIS (CouchDB 3.5.1, run 46555641020): predicates run at the source before the key-ordered limit, with import
identity. CouchDB refuses string-length and date predicates. SQL Server and ClickHouse already had this. No DNA change.

## 2026-11-30 - Native data import for Couchbase

Couchbase reads collections over the query service (eight consecutive runs from 46544020266, Community 7.6.2). Limit: an
index-free scan of a collection created moments earlier can return only some documents (seen once in six early runs);
documented. No DNA change.

## 2026-11-30 - Native data import for Oracle, RavenDB, BigQuery, QuestDB and Litestream

Oracle (run 46536646154, Oracle Database Free 23), RavenDB (run 46536524234, unsecured server: client certificates not
exercised), BigQuery (run 46538156452, bigquery-emulator, not Google), QuestDB (run 46538778677) and Litestream's restored
SQLite file through the SQLite reader (run 46539966748). No DNA change.

## 2026-11-30 - Native data import for pgvector and Vercel KV; SQLite and TON unit tests repaired

pgvector uses the PostgreSQL reader (real pgvector) and Vercel KV the Upstash reader (an Upstash-compatible proxy, not
Vercel), run 46534761995; PgVectorOASIS now references Npgsql 9.0.3. SQLite 229/229 and TON 61 pass (7 skipped): a
database provider no longer generates wallet keys, so the SQLite test checks a stored secret stays encrypted. No DNA
change.

## 2026-11-30 - Provider unit test projects repaired; four providers named

A local sweep of provider unit test projects (CI runs none of them) found projects that no longer built or described
removed behaviour; they now pass. Databricks, Redshift, Snowflake and Xata never set ProviderName or ProviderDescription:
fixed. Still failing: SQLite (5) and TON (2) handed to the COSMIC session; Cosmos, Hashgraph, NEAR, Polkadot, IPFS,
Neo4j (2), Web3Core and AWS native tests need external SDK packages or live nodes. PLANOASIS is declared in the
BlockStackOASIS namespace (left as is: renaming a public type breaks callers). No DNA change.

## 2026-11-30 - Native data import for Pinecone

PineconeOASIS reads a serverless index's namespaces and vector metadata (run 46515622649, Pinecone Local; not Pinecone
itself). No DNA change.

## 2026-11-30 - Native data import for Upstash and Tigris

Upstash reads over its REST API (run 46509971614, through the serverless-redis-http proxy); Tigris delegates to the shared
S3 reader (run 46510812705, MinIO). Neither service itself has been exercised. No DNA change.

## 2026-11-30 - Native data import for ArcadeDB

ArcadeDBOASIS reads a caller's ArcadeDB types through the read-only query endpoint (run 46499856595, ArcadeDB 25.10.1).
No DNA change.

## 2026-11-30 - Native data import for PouchDB Server

PouchDBOASIS shares the CouchDB reader (run 46495502898, pouchdb-server 4.2.0). The CouchDB reader now accepts http only
where private addresses are allowed. No DNA change.

## 2026-11-30 - Native data import for AWS S3, AWSOASIS, Milvus and Zilliz Cloud

The S3 reader moved to the shared S3 base, so AWSS3OASIS has it (run 46488312838, MinIO); AWSOASIS reports itself through
the DynamoDB reader (run 46488839889, DynamoDB Local); Milvus and Zilliz share one REST reader (run 46489371085, real
Milvus). AWS and Zilliz Cloud themselves have not been exercised. No DNA change.

## 2026-11-30 - Native data import for Neon, Nile and Fly.io Postgres

NeonOASIS, NileOASIS and FlyIOOASIS inherit the PostgreSQL reader (run 46482559562, against stock PostgreSQL 17; the
hosted services themselves have not been exercised). No DNA change.

## 2026-11-30 - Native data import for Azure Blob, Cloud Storage and the Redis family

Azure Blob Storage (run 46470400029, Azurite only; the older integration test project no longer repeats items, so it
builds), Google Cloud Storage (run 46472443814, fake-gcs-server only) and Valkey, KeyDB, Dragonfly and Garnet through
the Redis reader (run 46475642779, each real server). Neither cloud service itself has been exercised. No DNA change.

## 2026-11-30 - Native data import for CockroachDB and S3-compatible storage

CockroachDB reads through the PostgreSQL reader after three catalog differences were handled (run 46465576733).
S3-compatible stores are read with the caller's own keys, passed against MinIO (run 46466323070), not yet AWS S3.
No DNA change.

## 2026-11-30 - Native data import for Turso

Reads a caller's database over the libSQL HTTP protocol with SELECT only; passed against libSQL server in CI
(run 46452542413). Not yet tried against hosted Turso. No DNA change.

## 2026-11-30 - Native data import for PocketBase

Reads a caller's collections with a superuser sign-in and GET requests only; passed against PocketBase 0.40.6 in CI
(run 46450790986). No DNA change.

## 2026-11-30 - Native data import for InfluxDB 2

Reads a caller's bucket with read-only Flux queries; each point is identified by its time and tags. Passed against
InfluxDB 2.7 in CI (run 46444515941). No DNA change.

## 2026-11-30 - Native data import for MySQL and MariaDB

PlanetScaleOASIS reads a caller's tables over the MySQL protocol in a read-only session; passed on MySQL 8.4 and
MariaDB 11.4 in CI (run 46440702312). Not yet tried against hosted PlanetScale. No DNA change.

## 2026-11-30 - Native data import for Firebase and Supabase; chain provider unit tests repaired

Both read a caller's project with GET only and passed in CI: Firebase Realtime Database against its emulator (run
46429455522, Cloud Firestore not covered) and Supabase against PostgREST over PostgreSQL (run 46430838090, not a hosted
project). The Optimism, Scroll, Base, Avalanche, Linea and Fantom unit test projects no longer compiled against their
providers; each now checks identity and honest activation failure offline (2/2 each, local).

## 2026-11-30 - Native data import for Cassandra and ScyllaDB

One shared reader over a supplied connection; both passed against real servers in CI (run 46424024178). Node addresses the
cluster reports are translated back to the checked host. No DNA change.

## 2026-11-30 - Native data import for DynamoDB

Reads a caller's tables with the keys the caller supplies, never the server's own; passed against DynamoDB Local in CI
(run 46416141995). Not yet tried against real AWS. No DNA change.

## 2026-11-30 - Redis import no longer writes to the source; partial batch results for Typesense, Solr and Qdrant

With INFO and CONFIG disabled, the Redis client library wrote a short-lived key on connect to test whether the server
accepts writes, so Redis native import was not read-only. SET and DEL are now unavailable to it. The write-counting test
failed without the fix (run 46395268250) and passed with it (46395435112). Typesense, Solr and Qdrant reported nothing
saved after a partly saved batch and dropped the cause of a failed save; fixed, unit tests pass locally.

## 2026-11-30 - Native data import for PostgreSQL, TimescaleDB, Redis, ArangoDB, Elasticsearch and OpenSearch

Each reads a caller-supplied connection, read-only, and passed against a real server in CI: PostgreSQL and TimescaleDB
(run 46386812840), Redis (46386811180), ArangoDB (46386812368), Elasticsearch and OpenSearch (46386813087). None has a
configured demo store, so no DNA change. Meilisearch native storage also passed on the save fix (46387637749).
Still open: dev deployment check and the import form on the sandbox website.

## 2026-11-30 - Fail-over, replication and balancing pass on real MongoDB, SQLite and SQL Server

The three-provider HyperDrive test passed on CI-owned containers (run 46369511709): MongoDB replica set, SQL Server 2022
and SQLite. It had only been runnable on a Windows machine with LocalDB; it now also takes a SQL Server password, and
workflow `hyperdrive-triad.yml` runs it. No shared Atlas, no product code or DNA change. This covers these three
providers only; the same checks for other provider combinations remain open.

## 2026-11-30 - Unmeasured providers rank last in geographic and cost routing

A provider with no measured latency was assumed to be 50 ms, and one with no cost 0.01, so it could beat a measured
provider. Unknown now ranks last; if nothing is measured the choice stays deterministic (Core 0584b22e8c). The test
failed without the fix (run 46345938739) and passed with it (run 46346232207). Selection logic only; no DNA changes.

## 2026-11-30 - Routing uses the provider costs configured in DNA

Selection never read `OASISHyperDriveConfig.CostConfig.ProviderCosts`; only costs set at runtime counted. Configured costs
are now the baseline and a runtime update still wins (Core fa484ed7a2). The test failed without the fix (run 46338765361)
and passed with it (run 46338811815). No configured costs means unchanged behaviour. Dev configures costs, so cost-based
and automatic routing there can now choose differently. No DNA key or value changes. Real-backend routing acceptance stays open.

## 2026-11-29 - Farcaster and Loom no longer advertised as storage

Both were already classified as non-record-stores. Their `ProviderCategory` is now `Social` (Network stays a capability),
so they are no longer offered as storage. Both providers build; 3/3 identity unit tests pass for each, now asserting the
exact category. No native storage credit; the baseline is unchanged. No DNA, deployment or hosted calls.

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

## 2026-11-29 — D1 soft-delete compatibility verified;133/163 unchanged

Original D1 default soft deletion is restored through the shared lifecycle owner. Native46243576954/sourcefd5103fb passes2sync/async modes: default Guid/key retained tombstones, preserved owner/name, fresh-instance read, deleted child exclusion and explicit permanent purge. SDK native count0/all owned cleanup true. Native baseline133/163 and earlier52source-bound proof are retained without52/legacy-case replay. Hosted/migration/current-runtime/other-interface/global gates remain open; no local output. [Compatibility ledger](D1_SOFT_DELETE_COMPATIBILITY_2026-11-29.md).

## 2026-11-29 — D1 native accepted; baseline133/163

Actual public FromLocalExplorer on unmodified Miniflare4.20260730.0/workerd passes26sync+26async plus2fresh-provider key modes in final coupled CI46241178097/source214e9e94. SDK independent native record count0/public disposal and all owned server/cache/store/build cleanup true. The unchanged legacy-refusal/preservation case is retained from46240324621 without replay. Registry133/133;30storage/specialized rows remain within238tracked projects/non-storage75. Hosted API/authentication/global durability, populated legacy migration, other interfaces/current runtime remain separate.

Shared canonical record/graph/index/version policy replaces duplicated child/serialization/false-empty logic. D1 legacy tables with data are preserved by activation refusal; no hidden empty catalogue or automatic migration. Test-host fixes use the pinned explicit API root and owned request/public disposal before Miniflare's synchronous exit hook. Unsupported sqlite_version diagnostic removed; no alternate query workaround or vendor patch. [Exact source/evidence/resource ledger](CLOUDFLARE_D1_NATIVE_2026-11-29.md).

Development advanced12peer commits to5013a54e/Core7be9563b. All12D1 paths are disjoint; preserve the peer CQL model/scalar/index batch, paired manifest and SDK packaging executable/lock fixes. Core changes affect CQL projection/model code; the sole HolonManager metadata change excludes inverse collections from scalar projection, not this provider's storage/serializer path. Combined shipping STAR API compiler46241800658/sourcee35c30fc passes against Core7be9563b; owned outputs/cache absent and0backend calls. accepted peer/other-provider backend suites are not replayed. No source DNA/deployed settings, shared Atlas calls, local runtime/build/download/env/results or new owner action.

## 2026-11-29 — Netlify runtime native accepted; baseline132/163

Actual public FromRuntime on unmodified official @netlify/blobs11.1.12 BlobsServer passes26sync+26async plus2provider-key modes in CI46238679086/source6eb2976e. Independent native data/metadata files0; server stopped and owned runtime/caches/build outputs removed. Native registry132/132;31storage/specialized rows remain within238tracked projects/non-storage75. This qualifies the explicit uncached runtime transport, not the original API constructor, managed global consistency/durability/IAM, current deployment, other interfaces or global HyperDrive behavior.

The API-prefix defect remains recorded in the original failed46213236778 receipt. Official runtime selection is explicit and requires a platform-provided uncached origin/token; there is no error-driven alternate path, client-side list filtering or patched vendor package. Direct runtime requests avoid the API signing hop, and final disposal closes owned clients. No source DNA setting/deployed config/credential was changed. [Exact evidence and design](NETLIFY_RUNTIME_TRANSPORT_2026-11-29.md). Accepted other suites were not replayed. Integrated Developmentfbab623d; running deployment acceptance remains separate.

## 2026-11-29 — map/alias SDK inventory corrected; native131/163 unchanged

Current source already implements Google Routes/Places/Geocoding, HERE Routing/Search and configurable MapLibre OSRM/Nominatim clients. Neo4jOASIS2 uses its canonical driver; Lance's pinned official SDK bridge is recognized. Niantic/WRLD report explicit unavailable errors; Holo Desktop stays obsolete. Removed stale October46/47-success-stub/missing-client claims without new native or hosted credit. Source SDK unknown1, current hash-bound missing-adapter negatives0; historical source reviews remain historical.

Exact tracked-byte hashes repaired for10native receipts whose previous hashes match only CRLF expansion; no receipt outcomes changed. Offline inventory46237802263 passed13unaffected checks; corrected source-hash/file-set guard passes46238086974 without replaying those13. Generated source projection preserves prior read-only capability/compatibility roles in structured metadata. Only8scoped matrix rows changed; existing native engine/date limits retained. [Evidence and decisions](MAP_SOURCE_INVENTORY_RECONCILIATION_2026-11-29.md).

OPORTAL docs now131/163 on dev5e499203/mainbe0f391b;23/23selected journeys and45/45source surfaces remain partial acceptance. No local build/download/env/results or shared Atlas operation;5/5inactive worktrees removed, last34.56GiBfree. Native/global/hosted/other-interface gates remain open.

## 2026-11-29 — Nile native accepted; baseline131/163

Actual public constructor on official Nile image83735c90 passes26sync+26async plus2Nile-key modes in CI46234560520/sourceb16869c2. Independent tenant-relation/product identity and all three raw native tables0 verified; owned container/volumes/image-if-new/cache/fixture/build outputs removed. Ordinary suite1218ms sync/2214ms async includes normal storage/key work, not hosted latency. Native registry131/131;32storage/specialized rows remain within238tracked projects/non-storage75. This verified source batch follows the30minute cadence; deployed/running revision is tracked separately, with no hosted/global/full-interface certification.

Two real protocol causes are fixed at one connection boundary: unsupported catalogue discovery and pooled-session reset(SQLState0A000). Nile uses builtin type loading and clean fresh sessions; Serializable transactions remain unchanged. All12PostgreSQL acquisitions use one protected factory whose default behavior is unchanged for other providers. No error-driven alternate transport, skipped reset on reused sessions, weaker isolation, DNA/deployed setting/shared Atlas/535/543/worker change or new owner action. Earlier failed and successful diagnostic receipts are retained; accepted other backends were not replayed. [Native receipt](NativeEvidence/nileoasis-native-2026-11-29.json), [diagnostic decisions](NILE_PROTOCOL_DIAGNOSIS_2026-11-29.md).

Disk cleanup remains5/5removed old worktrees after integration/preservation, latest34.87GiBfree with only2active checkouts; no local runtime/SDK/env/build/database/results created. OPORTAL23/23selected journeys/45source surfaces stays scoped; its dev/main docs and current demo/progress rollups are synchronized. Managed AI/paid/device/public-catalogue/global HyperDrive gates remain open.

## 2026-11-29 — LanceDB embedded accepted; native baseline130/163

Official SDK0.41.0 passes26sync+26async plus2persisted provider-key/fresh-instance modes on actual Lance datasets in CI46230679032. That enclosing job failed obsolete unconfigured cloud examples; both real SDK native cases passed and those examples are removed. Green CI46231538878 adds one real custom-record round trip/type/exact-decimal/empty-table/worker check and14affected ownership controls. Accepted52baseline checks were not replayed. All owned fixture/process/cache/build cleanup true; both small artifacts verified in memory without local files. Registry130/130;33storage/specialized rows still lack native baseline;238tracked projects/non-storage75unchanged. Managed cloud/legacy-table migration/other-interface/current merged-graph/global HyperDrive gates remain separate.

Shared HolonGraphWritePlan no longer drops compatible derived Holon runtime markers/custom fields during save snapshots. Interface-only canonical projection and all capture/publication guards remain. No DNA/shared Atlas/535/543/worker configuration changed. The verified batch preserves peer Development e3b1d13f/Coref282f4fc and its paired manifest;17peer Core changes are in model/migration/index/session files, not the canonical serializer or graph/publication contracts used by this cohort. Current merged-graph deployment is not claimed from frozen receipts. [Native receipt](NativeEvidence/lancedboasis-native-2026-11-29.json), [derived repair](LANCEDB_DERIVED_RECORD_REPAIR_2026-11-29.md).

Netlify remains unaccepted: the official development API loses list-prefix parameters when reconstructing its internal URL. Frozen failure46213236778 is documented without unchanged replay, vendor patch or client-side filtering. The existing hosted action is separate. [Upstream blocker](NETLIFY_NATIVE_SERVER_BLOCKER_2026-11-29.md).

## 2026-11-29 — cleanup complete: 5/5 reviewed old worktrees removed

Development ad8b20fe integrates the verified tracker work and reconciled Miden/WEB4 histories while preserving peer COSMIC Core685be921 and paired pins. Removed docs-hosting, dead, Miden, tracker and WEB4memory checkouts only after source integration/reconciliation; each path and Git registration is absent.894protected files/29,245,391bytes are preserved and verified outside the checkouts. Latest drive free34.97GiB; concurrent cleanup is not credited.8,954ignored compiler files(~2.79GiB) were also removed. All owned temporary helpers are deleted; no local runtime/environment/download/build created. The main COSMIC/CQL checkout and designated HyperDrive task checkout remain protected; the latter has150uncommitted status rows(124already reflected in Development,19different files and7private gitlinks needing separate review). [Final cleanup evidence](WORKTREE_CLEANUP_COMPLETE_2026-11-29.json).

Five changed read-only adapters(Ritual/Bittensor/Blockscout/ENS/Decentraland) pass CI46224020862:5/5provider cases, each5/5capability-v1checks. Earlier accepted seven-chain/native suites were not replayed. Shipping STAR API/provider graph passes CI46224773016and combined-Core CI46225987760(087f8b73),0errors, manifest checks and owned cache/output cleanup. Frozen receipts identify exact sources; this is not a hosted/full-interface acceptance claim. Native129/163and registry129/129remain unchanged; OPORTAL23/23selected journeys and45/45source surfaces remain scoped, not100%complete. Shared Atlas/535/543and DNA settings untouched. No new David actions.

## 2026-11-29 — remaining34rows audited without backend replays

All34family rows lacking native credit are enumerated in [the eligibility audit](REMAINING_PROVIDER_ELIGIBILITY_2026-11-29.json). They include non-record-stores, obsolete/covered/runtime components,2controlled-only targets, the real Nile protocol blocker and unverified product-native/account/record-contract paths. Existing Claude Farcaster/Loom classifications are linked; generic family labels are preserved, so129/163is unchanged rather than inflated. Managed-service owner actions no longer claim Deno/Fauna/Nile lack local engines; PLAN endpoint context corrected from current source. No new owner action/backend call. Global broader-provider/hosted WEB4 gates remain open; accepted routing proofs preserved.

## 2026-11-29 — subscription tariff contract repair in qualification

Development3a2326deployed successfully to all7WEB4–WEB10services; required portable compiler46210869827passes. Subscription CI46210869769passed154ledger checks and1426WEB4application tests(154skipped), then3/445SDK cases failed at a stale27-row assertion: the legitimate explicit14operation registry produces42rows across3providers. Core6ca5ce742569274842e306f401c62421a194906aupdates only the test to pin the exact14operation contract and verify42derived rows while retaining duplicate/unknown rejection. Focused CI46212056512passes3/3failed cases,0skip, including exact-operation/complete/duplicate/unknown assertions; no production pricing/DNA/billing policy change, no native/provider replay. Full-site and global HyperDrive gates remain open.

## 2026-11-29 — Holo Unity accepted; native baseline129/163

Actual portable Unity constructor CI46209140460on68ea2f573235371c2d870a20e094f08cd4460389/Core2d0765b35425210626e05b822b8fc87de568231bpasses26async+26sync plus2provider-key round trips on official Holochain0.7.1 and the verified shipped hApp. Same canonical HoloOASIS identity, not another admitted HyperDrive provider. Artifact15289031582(3415B,SHA256d72c57f8129c90cff93256019ac19a78d48c290bf1948abadc809d9d025e12eb) proves conductor/process teardown, admin port absent and owned native fixture/cache/ignored-output cleanup. No old canonical/Desktop/backend replay or local runtime. Android/player/device/multi-device/other-interface/hosted gates remain separate.

Five Core files now compile for both .NET10andnetstandard2.1: four internal set parameter types are portable, three null guards equivalent, and split-fragment batches keep the same bounded ordered Guid arrays and all access/identity/payload checks. Actual Holo native acceptance is not full current-graph CQL certification. First two failed build receipts and cleanup are retained in the Holo Unity report.

## 2026-11-29 — original missing native receipts70/70 recovered

All70previously documented native successes missing from the registry are now hash-bound to original successful jobs, actual constructors, canonical26-per-mode assertions, source/workflow/log hashes and explicit original cleanup limits. This last group adds16retained receipts; combined pending batch adds19including Eclipse/Telos/SEEDS. No accepted backend rerun or new provider credit. With the newly accepted Unity compatibility row, registry129/129 matches native baseline129/163;34storage/specialized rows still lack native baseline. Tracked projects238(non-storage75) unchanged. Native project rows are historical scoped proofs, not129hosted/all-interface/unique-provider/current-graph certifications. OPORTAL23/23selected journeys and45/45source inventory remain separate from full-site acceptance. No new David action/shared Atlas/535/543/DNA/worker changes.

Updated29November2026UTC. Native project-row baselines are scoped historical receipts, not full hosted/current-graph or all-interface certifications.

| Scope | Done/total |
|---|---|
| Tracked provider projects |238/238|
| Native storage/specialized project rows |129/163|
| Hash-bound native registry |129/129|
| Original missing native receipt recovery |70/70|
| OPORTAL selected new representative journeys |23/23|
| OPORTAL source surfaces inventoried |45/45|

## 2026-11-28 — Zilliz native storage accepted: 128/163

CI46203812436 on 06d09a8db363ab5fefb51f0087e5c992b7dc5e97 passed26async+26sync, plus2actual Zilliz provider-key round trips with no inner Milvus key. Independent native reads: oasis_avatars0, oasis_avatar_details0, oasis_holons0. Artifact15286738494 (2729bytes, SHA256 bb6ac6fedc70910b85341a45c73d969369d7be5fb43239ab14f56fdffe8d25c1). All5owned cleanup assertions true; no local runtime/build/download/output. Hosted Zilliz Cloud/TLS/IAM/retained data and other interfaces remain separate. Canonical Milvus/CQL code untouched. Hash-bound registry96/128; original reconciliation38/70,32missing; no accepted suite reruns. Seven deployment statuses for previous Developmenteef6961382fb were read back successful; that is metadata, not hosted or loaded-DNA acceptance. Shared Atlas calls0, deliveries535/543 untouched, workers/DNA unchanged; no new David action.

## 2026-11-29 — retained native registry51/70 reconciled; no reruns

Thirteen existing product-native successes from CI45535697095 are now hash-bound: CouchbaseOASIS, ClickHouseOASIS, PgVectorOASIS, ChromaOASIS, QuestDBOASIS, ArangoDBOASIS, PouchDBOASIS, InfluxDBOASIS, NATSJetStreamOASIS, NostrOASIS, SurrealDBOASIS, ArcadeDBOASIS, CouchDBOASIS. Both original data rows, real shipping constructors, successful per-provider2/2cases and immutable26-per-mode/fixture cleanup assertions verified;12provider trees unchanged, current-source differences are recorded explicitly. Original physical image/cache/build-output/fixture-absence assertions were not present and are not invented. Registry109/128; original missing-native reconciliation51/70,19missing. Baseline128/163 unchanged by recovery; global/hosted/all-interface gates stay open. No accepted backend reruns, local runtime/download/environment/build/database/results, shared Atlas operations,535/543/worker/DNA changes or new David actions.

## 2026-11-29 — delegated native receipts recovered without replay

Original Eclipse46101901966, Telos46101946563andSEEDS46101275004real-native successes are now hash-bound. Actual constructors,26checks per mode and the delegated identity helper prove avatar save/load/update and holon key round trips carry the outer identity and reject inner Solana/EOSIO keys. Antelope independently verifies empty native tables; original fixture-absence/owned-process cleanup and build/cache limitations are explicit. Recovery54/70, registry112/128,16missing; baseline128/163 unchanged. No native reruns, new owner action, laptop runtime/build/download/env/database/result or shared Atlas/535/543/DNA/worker changes.

## 2026-11-29 — preserve current COSMIC batch and qualify portable compiler

Current peer Rootaf8a6392708354a29aad638ebe52ba5a178e05d8/Coredd87babb938cb470070b65d1776926af097eb062advances native type-fragment/XML mapping across23Core files and the three CQL providers. Merge Core15ee147ff6b0a2c10c225b4a87afb61149290fd0preserves that complete batch plus the5portable API corrections; no overlapping source conflict. Root preparation preserves every peer source/document change and only replaces the paired Core pin. Holo Unity provider/SDK/runtime source still matches native46209140460; that receipt remains frozen. The combined graph gets a compiler-only gate for Core.NET10/Core.netstandard2.1/Unity.netstandard2.1 with0backend calls and0native tests. The permanent compile guard also runs for future Development Core/Holo source changes. No full current-graph CQL/runtime/provider certification inferred.

## 2026-11-29 — combined portable graph compiler accepted

CI46210319022on6cffaeee172cb8d192a4f51fc0c33007faa7dd13/Core15ee147ff6b0a2c10c225b4a87afb61149290fd0successfully emits Core.NET10, Core.netstandard2.1 and Unity.netstandard2.1 binaries while preserving Rootaf8a6392708354a29aad638ebe52ba5a178e05d8/Coredd87babb938cb470070b65d1776926af097eb062. Artifact15289537626(922B,SHA25619f56df52c9562437cd46707f58c894782ecaf5dfd9a76d04ee816860822e62a) verifies0backend calls/0native tests and owned build/cache cleanup. Actual Unity native52/52plus2keys remains the separate frozen46209140460receipt. All70missing old native receipts are recovered without backend replays;129/129registry matches129/163native project-row baselines. No full current-graph CQL/hosted/device/global reliability claim.

## Next work and release boundaries

- Nile official first-party database image, actual constructor: CI46204722388and diagnostic46205454787failed before suite receipt with all owned cleanup verified; Npgsql9.0.3 receives ParseComplete while expecting RowDescriptionMessage. No Nile acceptance or plain-PostgreSQL substitute. Existing hosted-account gate remains separate.
- Eligible providers must complete their scoped acceptance before global HyperDrive automatic failover, replication and load-balancing gates. These global gates remain open.
- OPORTAL paid subscriptions, admitted AI, remote map/tiles/Unity/device, published ONODE lifecycle/peers and per-screen remaining actions/hosted acceptance remain open. Latest portal dev735b4e16 and docs-main5082401e correct stale provider notes; no newer peer product source was found.
- HoloOASIS.Desktop remains obsolete. Aura is a constructor compatibility entry with canonical Neo4j identity, not a separately admitted provider.
- Preserve shared Atlas test standdown and protected535/543. No credential, DNA or worker changes in this batch. No new laptop runtimes or disposable outputs; CI owns all native builds and exact cleanup.

## Evidence and coordination

Read [provider matrix](PROVIDER_MATRIX.md), [release gates](HYPERDRIVE_V2_CURRENT_RELEASE_GATES.md), [full status](LATEST_FULL_STATUS_2026-11-28.json), [engineering ledger](GPT_HYPERDRIVE_LEDGER.md), [cleanup ledger](WORKSPACE_CLEANUP_LEDGER.md) and the single [owner list](../Release%20and%20Status/ACTIONS-FOR-DAVID.md). Claims live only on the claims branch. Current COSMIC claims/status are checked before each provider.

Previous status entries are preserved verbatim in [29November checkpoint](Archive/CURRENT_STATUS_CHECKPOINT_2026-11-29.md), including earlier pending and superseded counts. Do not rerun accepted suites based on historical pending notes.

## Work log 2026-11-29 (provider capability probes)

- Safe, Push Protocol, Proof of Humanity and Holonym pass capability-v1 5/5 (run 46313272806, Development b50b0bfe). Safe and Push default endpoints fixed (old Safe host only redirects; api.push.org certificate names another host).
- Still open from this stream: Connext/Everclear API origin down; Gelato needs David's API key; Galadriel devnet retired; MapLibre needs a maps-specific probe; Akash and Ready Player Me API hosts no longer resolve; Ankr needs a key.

- 2026-11-30: Civic, Self Protocol and Reclaim pass capability-v1 5/5 (run 46339635703). Reclaim could never activate before (403 without a User-Agent).

- 2026-11-30: Provider lifecycle sweep (Development ae5d2795, plus Goldsky/SubQuery 8eef4044): 14 providers can be reactivated after deactivation, and activation now fails on error responses where it reported success. Build-verified; these providers need accounts or user projects for live runs.
