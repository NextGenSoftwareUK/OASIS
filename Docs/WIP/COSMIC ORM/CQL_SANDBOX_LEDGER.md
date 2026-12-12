# CQL sandbox workstream ledger

Branch `work/cql-sandbox-providers` (worktree `C:\Source\OASIS2-cql-sandbox`). This workstream covers the live WEB4 CQL sandbox and provider CQL demos. ORM/EF parity rows belong to the COSMIC ORM roadmap session in `C:\Source\OASIS2`.

## Progress

- Done: 14 of 15 priority providers have a live sandbox demo. The live sweep on 24 Nov passed 208/208 presets across 107 providers.
- Done since last update: InfluxDB/Weaviate hosted registrations (Development `59094ffc`, by the roadmap session); confirmed CI green.
- HoloOASIS cold start: the timing log (Development `d0e8cc33`) shows conductor connect 2.2s, then 96.1s for the persisted cell to start running (Holochain network join), then about 1s to install, activate and check the fixture, about 98s in all. That is inside the 480s budget. The earlier 7-minute boot could not be measured after the fact; the log line will show which phase is slow if it happens again.
- Done: browser check of the live CQL Playground (HoloOASIS returns its 3 teaching records). Web4Site 6930aff removes 49 laptop-only pwsh launcher steps from the public page; Web4Site f301621 adds sample records so the built-in MongoDB/SQLite/Neo4j presets return rows for new visitors (verified live). Both are on Web4Site `work/cosmic-cql`; public promotion waits on David.
- First federation sweep: 129 of 208 passed in the first run; the failures were an expired test token and a WEB4 redeploy mid-run. Optimism, Linea and Scroll pass on retry.
- Done 25 Nov: clean full live sweep, 208/208 plain presets and 208/208 federation presets across 107 providers (Development `e88664cd`). IPFS/SOLID/ActivityPub test projects now reference the WebAPI project and build in CI (run 45528232647, `11c7dbdd`). Web4Site 3099bf0 hides 127.0.0.1 local-demo links for public visitors.
- Done 25 Nov, browser check of every sandbox tab on the live page with a fresh demo session. Import Your Data: demo shop created in MongoDB, SQLite and Neo4j; preview, import (5 created) and the first holon read separately from all three stores. Failover: with MongoDB offline for the session, the load failed over and SQLite served the replica. COSMIC ORM: all four steps OK (save graph, load with children, query children, find by metadata). Ask Your Data is the only tab not working; it is blocked on David (free WEB6 model route).
- Cosmetic, not fixed: the failover route JSON shows provider enum numbers (47, 49) rather than names; the route table below it is readable.
- Remaining work in this lane is blocked on David (see Blockers).

## Blockers

- Ask Your Data tab: the code is finished on Web4Site `work/cosmic-cql`, but WEB6 dev has no zero-price model route (`WEB6_FREE_ROUTE_UNAVAILABLE`). David needs to add a Gemini free key, an OpenRouter key or an Ollama endpoint (ACTIONS-FOR-DAVID, "WEB6 Ask your data Development demo entitlement").
- Blockscout sometimes shows unavailable after a restart because a public read takes more than 15s during its one startup activation. Retries cover only 5xx errors by design; no code change, it recovers on a later restart.

- TRON: needs a TronGrid API key from David (`COSMIC_TRON_PUBLIC_READER_KEY`, see ACTIONS-FOR-DAVID.md).
- InfluxDB/Weaviate live demos: need hosted accounts and read-only tokens from David (ACTIONS-FOR-DAVID.md, "Hosted InfluxDB and Weaviate read-only CQL sources").
- HyperDrive session answers (24 Nov): the IPFS catalogue root reset on every boot is fixed on `work/hyperdrive-triad` (`f4bd7089`, new DNA key `IPFSOASIS.CatalogueRootPointerPath`) and deploys with its next batch. The Neo4j->SQLite sequence 14 hold is the designed hold and waits on David's approval (ACTIONS-FOR-DAVID I1).
- Originally handed to the HyperDrive session on 24 Nov: live replication Neo4j->SQLite blocked at sequence 14 (`COSMIC_REPLICA_LINEAGE_CONFLICT`), and the IPFS replication source has no persisted catalogue identity.

## Live sweep 25 Nov 2026

- Dev sandbox catalogue: 107 providers, 103 with presets, 412 presets (206 Rows, 206 Federation). Only BlockscoutOASIS is unavailable.
- Result: 411/412 first pass and 412/412 after one retry. The single miss was ArweaveOASIS `public-records`, which hit its 5-second budget once on a slow public gateway (CQL_QUERY_CANCELLED); three retries took 2.1-2.3 s each.
- The earlier 129-ok / 79-bad sweep came from the sweep script's sandbox token expiring mid-run (every later call was a 401), not from the service. The script now refreshes the token every 4 minutes and after any 401.
- I1 (Neo4j->SQLite sequence 14): David chose to keep SQLite's v18. A one-shot `--cosmic-retire-held` command is on `work/i1-retire-held`. It waits for David's approval of the exact request before its single run on dev.
- Legacy Neo4j->SQLite backlog (25 Nov): after I1, sequences 15-40 were frozen to the pre-V2 target id and held one at a
  time as COSMIC_REPLICATION_ROUTE_UNBOUND. With Development 091b3998 deployed, all 26 were resolved on dev, oldest first,
  through the reviewed commands. 15 were retired because SQLite already held newer versions (roots 715eb09e at v18 and
  8a5b0867 at v13). 11 were installed as baselines because SQLite did not have the root (seq 18-23, 26-28, 34, 37). Every
  run exited 0. Re-inspection shows them Completed, with the installed roots present in SQLite. Requests are kept on the
  dev volume under /data/COSMIC/ReplicaRepair/legacy/. 535/543 untouched.
- Paused 26 Nov 2026 (weekly usage 90%). Stopped after: Blockscout single read budget (Development 71232347), CQL query-phase elapsed diagnostics (19df1d4a) plus ONODEManager pin fix (4907a46a), and native payload in demo copies (Web4Site 4b6ed77). Next on resume: AFTER_DEMO_BACKLOG "Virtual Holons and hybrid import", or typed native scalars in demo copies.

## Live check of the server-side text endpoints, 29 Nov 2026 (dev 2e1117ad)

- `POST /api/data/query-cql/sql`: compiles and runs on SQLite (200); `execute:false` returns the statement; non-SELECT and
  unknown providers are refused with clear messages. `FROM` takes provider names, for example `FROM SQLLiteDBOASIS`.
- Sandbox page (public site, demo session): session starts, 105 sources load, SQL box runs SQLite.
- BROKEN: every MongoDB CQL read (Rows, COUNT, Federation, typed and SQL) returns 503 with Mongo code 8000. Likely cause:
  since the 29 Nov concrete-type change, every Mongo read opens a Snapshot session and captures the concrete catalogue,
  even when nothing is enrolled; shared Atlas rejects it. Handed to gpt-cosmic through the Tech Lead.
- Neo4j on dev is unavailable by design (Railway deployments stopped to cut cost). The page hides the three-store
  federation preset while it is down.
- `POST /ask`: reaches WEB6 but cannot draft (no free model route; daily-allowance refusal for a new demo avatar). Waits
  on the WEB6 free-route key already in ACTIONS-FOR-DAVID.

- RESOLVED 29 Nov: MongoDB CQL outage fixed by Development 8d287301 (unenrolled reads skip the concrete-catalogue
  capture; profiler regression test on a local replica set, which fails without the fix). Verified on dev 4aa724d68: rows,
  COUNT, projection and federation reads return 200, no Mongo errors in logs. Follow-up cb6f4a6d6b7: cancellation is reported
  as cancelled again, and MongoDBOASIS unit tests are 647 passed, 1 skipped (were 18 failing).

## 2026-11-29: DuckDB native data import

- `DuckDBOASIS` implements native data import from an uploaded `.duckdb` file: read-only, external access and extension loading disabled, base tables only. DuckDB unit tests 19/19 and bootloader reader tests 3/3 passed locally. Not yet exercised against the deployed dev WEB4.
- Native import: 9/238. Virtual holon mappings remain 3/238.
- 2026-11-30: dev lists 9 import providers and `POST /api/native-data/DuckDBOASIS/sources` returned the table of a real uploaded file. The Playground's own-database form now offers DuckDB (Web4Site d75207d).

## 2026-11-30: Arweave native data import

- `ArweaveOASIS` imports a wallet's public transaction headers through a caller-supplied gateway. Arweave unit tests 71 passed, 1 skipped; bootloader reader tests 3/3; the public gateway's response shape was checked directly. Native import: 10/238.
- Open: verify on deployed dev, then publish the Playground form entry.
- 2026-11-30: Arweave import verified on deployed dev with a real wallet: sources, preview of 2 records and an import of 5 (5 created, 0 failed). `arweave.net` returns no transactions for some older wallets even when queried directly, and one first call on a wallet failed with NATIVE_IMPORT_READ_FAILED then returned 0 records on retry. The Playground option is published (Web4Site 09c951b).

## 2026-11-30: CouchDB native data import

- `CouchDBOASIS` imports from a caller's CouchDB. CouchDB unit tests 44/44 and bootloader reader tests 3/3 passed locally; the integration project builds. A real-server test runs in the `couchdb-native-cql.yml` workflow. Native import: 11/238.
- Open: CI real-server result, deployed dev check, then the Playground form entry.
- 2026-11-30: CouchDB real-server acceptance passed in CI run 46371917545 (a5aea96747); dev lists CouchDBOASIS (11 providers). No public CouchDB was available for a deployed import check. Playground option published (Web4Site 242d5b7).

## 2026-11-30: Meilisearch and Solr native data import

- Readers for a caller's Meilisearch and Solr. Local: import unit tests pass (Meilisearch 3/3; Solr project 51/51), bootloader reader tests 3/3. Real-server tests run in `meilisearch-native-import.yml` and `solr-native-import.yml`. Native import: 13/238.
- Found: 11 of 42 Meilisearch unit tests (storage save paths, not import) fail on Development; handed to the HyperDrive session.
- Open: both CI results, deployed dev check, then publish the Playground options.
- 2026-11-30: Meilisearch (CI 46383798802) and Solr (CI 46383798267) real-server import acceptance passed; dev lists both (13 providers). No public server was available for a deployed import check. Playground options published (Web4Site 25a853c).

## 2026-11-30: Typesense native data import

- Reader for a caller's Typesense; its 3 import tests and bootloader reader tests 3/3 passed locally. Real-server test runs in `typesense-native-import.yml`. 20 readers are registered (including HyperDrive's PostgreSQL, TimescaleDB, Redis, ArangoDB, Elasticsearch and OpenSearch, verified by that session, not here).
- Found: `BatchCountsOnlyAcknowledgedWritesAndHonoursStopContinue(True)` fails in Typesense storage (not import); handed to the HyperDrive session.
- Open: CI result, deployed dev check, then publish the Playground option.
- 2026-11-30: Typesense real-server import acceptance passed (CI 46398240871), 41/41 unit tests on d3dae744b5, dev lists it (20 providers). Playground option published (Web4Site c1e510c).
- 2026-11-30: Playground own-database form now offers PostgreSQL, TimescaleDB, Redis, ArangoDB, Elasticsearch and OpenSearch (Web4Site 8f626ed). Live check: all 20 types listed; an OpenSearch request reached dev and refused localhost. No real import was run through these six forms.

## 2026-11-30: Qdrant native data import

- Reader for a caller's Qdrant. Qdrant unit tests 41/41 and bootloader reader tests 3/3 passed locally; real-server test runs in `qdrant-native-import.yml`.
- Virtual mappings for PostgreSQL assessed, not started: needs `INativeDataQueryProvider` (typed predicates, projection, snapshot reads) plus the controller and Playground connection lists.
- Open: CI result, deployed dev check, then publish the Playground option.

## 2026-11-30: Weaviate and SQL Server native data import

- Local: Weaviate unit 41/41, SQL Server unit 26/26, integration projects build, bootloader reader tests 4/4 on the merged list. Real-server tests run in `weaviate-native-import.yml` and `native-import-sqlserver.yml`. 29 readers registered.
- SQL Server also implements the virtual mapping query contract (typed predicates before limit).
- HyperDrive dropped its duplicate SQL Server reader.
- Open: CI results, deployed dev check, publish Playground options.

## 2026-11-30: SurrealDB, Chroma and ClickHouse native data import

- Local: SurrealDB unit 23/23, Chroma 53/53, ClickHouse 56/56; integration projects build. Real-server tests run in their own workflows.
- ClickHouse identity: unique sorting key (whole-table check, 10 s) else SHA-256 of the row.
- ClickHouse virtual mappings: draft design only (`CLICKHOUSE_VIRTUAL_MAPPINGS_DESIGN.md`).
- Open: CI results, deployed dev check, publish Playground options.
- 2026-11-30: real-server import acceptance passed for Weaviate, SQL Server (46481081291), SurrealDB, Chroma and ClickHouse (46496361732) after two test-data/expectation fixes. Dev lists Weaviate and SQL Server; SurrealDB, Chroma and ClickHouse were not deployed yet. Playground options for the five (and PlanetScale) are still to publish.
- 2026-11-30: dev lists SurrealDB, Chroma and ClickHouse (46 readers). Live Playground has 32 own-database types, adding Weaviate, SQL Server, SurrealDB, Chroma, ClickHouse and MySQL/MariaDB/PlanetScale; SQL Server, ClickHouse and SurrealDB requests reached dev and refused localhost. gpt-cosmic's saved-mapping controls for PostgreSQL, TimescaleDB and DuckDB (Web4Site bd21793) remain on work/cosmic-cql, not live. Newer HyperDrive readers have no option yet.
- 2026-11-30: Playground own-database form now covers all 50 readers dev lists. Live check of the 18 newest: 16 refused localhost; the DynamoDB and Google Cloud Storage forms reached the services, which rejected dummy credentials. No real import was run through them.
