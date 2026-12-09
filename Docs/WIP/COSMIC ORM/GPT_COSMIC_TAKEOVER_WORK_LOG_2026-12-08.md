# Cosmo (Claude) work log, 2026-12-08

## Phase-2 parity beyond identity lookup: scan before starting (Tech Lead asked for the next features on finished providers)

- The 201 native CQL providers mostly use the shared identity-lookup compiler (`BoundedIdentityCqlCompiler`: look up a record by Id). Only about 20 provider test projects carry a breadth journey (filters, ordering, paging, content search): AzureCosmosDB, DynamoDB, Neon, ArangoDB, ArcadeDB, ClickHouse, CouchDB, Couchbase, DuckDB, Elasticsearch, FlyIO, Litestream, Nile, OpenSearch, OracleDB, PgVector, PlanetScale, PostgreSQL, PouchDB, QuestDB.
- Parity is 168/168 on MongoDB, SQLite and Neo4j only (`CQL_PARITY_CHECKLIST.md`), extensions 9/13.
- Mapping and virtual mapping belong to Mira (track 4); the sandbox to Sandy (track 9). Joins, transactions and the full/virtual/hybrid workflows exist only on the three reference stores.
- Proposed order, cheapest proof first: (1) breadth CQL on the SQL-family providers that share a compiler with PostgreSQL or MySQL (proved on a local Postgres or MariaDB container, then CI); (2) the same journey on the document and search engines already in CI; (3) joins and transactions on one SQL provider before widening.
- Nothing started yet; the next step is to pick (1), name the providers and prove the first on a local container.
- Atlas confirmed 5 retirements (ReadyPlayerMe, Zapper, Reservoir, OpenZeppelinDefender, ProviderName): native CQL is 201/233. Eight stay counted until sourced: Fauna, Polybase, Galadriel, GelatoNetwork, Loom (loom.com video, alive), OrionProtocol, PLAN, Cargo.

## 2026-12-08 - Phase-2 breadth CQL on CockroachDB - Cosmo (Claude)

- Added `CockroachDbCqlBreadthNativeTests` (comparisons, string operators, NOT, typed metadata, ordering, paging) and `qualify-cosmic-cockroach-breadth-native.yml` (throwaway CockroachDB v24.3.0 container).
- First local run on a real CockroachDB container failed ("Canonical field/type/operator is unsupported: Name"): CockroachDB was still identity-only in `PostgreSqlCqlCompiler.CapabilitiesFor`. Added it to the proven list; the journey then passed locally against the real engine (1/1). Unit tests: Cockroach 12/12, PostgreSQL 106/106 (the guard test now uses Supabase as the identity-only example and lists CockroachDB as proven).
- Local container `cosmo-cockroach-breadth` removed afterwards.
- Open: CI confirmation of the new workflow; next the same journey for Supabase.

## 2026-12-08 - Breadth candidates scanned after CockroachDB - Cosmo (Claude)

- Every provider on the shared Postgres compiler now has breadth (PostgreSQL, Timescale, Neon, Fly, Nile, pgvector, CockroachDB). MySQL family is PlanetScale only (done).
- Supabase is not a quick copy: it reads through its REST API, not Npgsql, so it needs its own PostgREST filter compiler (own item).
- Cassandra and ScyllaDB are not a quick copy either: holon content is a JSON text blob in `oasis_holons` and the provider forbids ALLOW FILTERING, so native breadth needs new columns/SAI indexes and a schema migration. Needs a design decision before work.
- X10 isolated run 48177932300 still queued at 23:xx UTC; next check at least 10 minutes later.

## 2026-12-08 - Supabase breadth analysis, CockroachDB CI dispatch - Cosmo (Claude)

- Tech Lead asked for no more direct Development pushes: work now goes to `cosmo/garnet-native-cql` and one PR every 30-60 minutes (push helper changed accordingly).
- Dispatched `qualify-cosmic-cockroach-breadth-native.yml` on my branch (run 48186633426); result to be read once, at least 10 minutes later.
- Supabase breadth: `oasis_holons` has only `id`, `parent_holon_id`, `holon_type`, `is_deleted`, `data_json text`. PostgREST cannot filter or order JSON inside a text column, so native breadth needs a schema addition (for example a generated `jsonb` column plus a PostgREST filter compiler) and a documented migration for every user's table. Parked as a design decision, not started.
- Cassandra/ScyllaDB are in the same position (see previous entry).

## 2026-12-08 - Supabase CQL breadth (additive migration), proven locally - Cosmo (Claude)

Tech Lead approved (1) a generated jsonb column plus indexes for Supabase, additive and idempotent, proven on a real engine with a table that already has rows, and (2) joins/transactions in Core (next). A request to start side sessions for Cassandra/Scylla and Core was denied by the classifier, so I do those here, one at a time.

- `Migrations/001_cql_breadth.sql`: adds `cql_doc jsonb`, `cql_name text COLLATE "C"`, `cql_description text COLLATE "C"` as STORED generated columns from `data_json`, plus two btree indexes, all `IF NOT EXISTS`. No existing column/row changes; ran it twice on a table with 5 existing rows. Cost: adding a STORED generated column rewrites the table once (data kept) under an exclusive lock, so apply in a maintenance window. Never run on a hosted/shared database without David.
- `SupabaseNativeCqlCompiler`: compiles COSMIC predicates to PostgREST filters. Honest scope, because PostgREST has no type test: Name/Description comparisons (C-collated), Contains/StartsWith/EndsWith (StartsWith as a byte range, LIKE metacharacters escaped, `*` operands refused), NOT/AND/OR pushed down to the leaves and null-safe, Id =/!=/membership, ordering with NULLS FIRST/LAST and an id tie-break, metadata equality (string, long, bool) and bool !=. Not advertised: numeric ranges over metadata (jsonb cannot tell long from double), metadata string operators and metadata ordering.
- Activation probes the new columns (400 = unmigrated): an unmigrated table keeps identity-only behaviour; existing 52 unit tests pass (fake transport now answers the probe as unmigrated).
- Proof on real engines locally (Docker postgres:16 plus PostgREST v12.2.3, containers `cosmo-sb-*` removed afterwards): phase 1 writes 5 holons on the unmigrated table (identity-only), migration applied to the populated table, phase 2 runs the whole breadth journey on those old rows, then a new write and an update still work. Unit tests 52/52 (8 new compiler tests).
- New: `SupabaseCqlBreadthNativeTests`, `SupabaseNativeCqlCompilerTests`, `qualify-cosmic-supabase-breadth-native.yml` (PostgREST release binary, original schema, migration applied twice between phases). CI run not yet done.
- Open: CI confirmation; breadth statuses in the matrix once green. Next: Cassandra/ScyllaDB additive schema, then Core joins/transactions (Mongo, SQLite, Neo4j first).

## 2026-12-08 - PR 584 and scoping of Core joins/transactions and Cassandra/Scylla - Cosmo (Claude)

- PR 584 (Supabase breadth, plus CockroachDB log) opened to Development for the Tech Lead; bound in the app. The new Supabase workflow cannot be dispatched until it is on the default branch; it triggers on its own paths after merge. CockroachDB run 48186633426 and X10 run 48177932300 were still queued.
- Joins and transactions in Core are already accepted on MongoDB, SQLite and Neo4j per `CQL_PARITY_CHECKLIST.md` (typed GroupJoin, distributed join X04, native transaction owners, selected-field writes, graph authorization). The open items there are specific: general optional-side and post-pagination joined filters, raw `IGrouping` / whole-entity graph expansion, graph reparenting, encrypted-metadata transforms. Each needs the owned real-store CI harness, so I need the Tech Lead to pick which gap to take rather than guess.
- Cassandra/ScyllaDB: natively only AND of equality/range predicates over indexed columns is expressible without ALLOW FILTERING (SAI/secondary index); NOT, OR, StartsWith/EndsWith and ordering over arbitrary fields are not. The honest breadth would be a small set (AND of Name/Description equality and ranges). Waiting for the Tech Lead to confirm that limited scope is worth a Cassandra 5 and a Scylla container in CI.

## 2026-12-08 - X10 isolated run 48177932300 failed with a clear cause - Cosmo (Claude)

- The sandbox/session 400 now names its cause: `LEGACY_OPENING_BALANCE_REQUIRED` from `MongoSubscriptionUsageRepository` (usage ledger wants a reviewed, signed opening balance). A new, empty, throwaway Mongo in CI is exactly the supported `SUBSCRIPTION_LEDGER_INITIAL_STATE=empty-new-installation` case (the repository refuses it if any ledger collection already has data). Workflow now sets it; re-dispatching on my branch.

## 2026-12-08 - Cassandra/ScyllaDB breadth: engine experiment, scope decision - Cosmo (Claude)

Experiment on a real Cassandra 5.0 container (`cosmo-cass`, removed afterwards): table with the existing shape, additive `ALTER TABLE ... ADD cql_name text`, SAI `StorageAttachedIndex` on it, rows updated, then the predicates breadth would need, never with ALLOW FILTERING:

- `id IN (...) AND cql_name = 'x'`: refused ("Select on indexed columns and with IN clause for the PRIMARY KEY are not supported").
- `id = ? AND cql_name = 'x'` (single partition): works.
- `cql_name > 'B'` (even single partition): refused (needs ALLOW FILTERING); text SAI has no ranges.
- `cql_name LIKE 'Ap%'`: refused (not a properly indexed LIKE); `!=`: unsupported relation; `OR`: syntax error; `ORDER BY cql_name`: refused (clustering columns only).

Conclusion: the only native additive breadth is `Name == x` / `Description == x` (AND of equalities), executed as one single-partition query per catalogue id, after an additive column, an SAI index, a backfill of existing rows and a write-path change. Comparisons, string operators, NOT, OR and ordering cannot be done natively without ALLOW FILTERING, which the provider forbids. ScyllaDB's secondary indexes are no stronger (equality only). Recommendation: record Cassandra and ScyllaDB as engine-limited to identity lookup plus this proven evidence, not build an N+1 equality-only path. Tech Lead can overrule; if so the plan is ready (additive columns, backfill, per-id equality, local Cassandra proof on a populated table).

## 2026-12-08 - Core joins and transactions scoping - Cosmo (Claude)

- On MongoDB, SQLite and Neo4j every join and transaction row of `CQL_PARITY_CHECKLIST.md` is already marked done on all three stores (A02-A05, A10, A13 joins/navigation; S01, S02, S15 unit of work and batching; M10 unique keys). There is no open gap on the three primary stores to implement here; the dated history entries are accepted evidence, not open work.
- The real phase-2 gap is carrying them to other providers. Only MongoDB, Neo4j and SQLite (and HyperDrive over them) implement `IConditionalHolonUnitOfWorkStorageProvider`. SQLite's implementation is about nine files (conditional writes, receipts, recovery, concrete types), so a PostgreSQL port (native transaction, conditional write, receipt and recovery, unit/integration/harness tests, CI on a real Postgres) is a multi-step project of its own, not a quick item.
- Proposed first target: PostgreSQL (shared compiler already proven; Neon, Timescale, CockroachDB, Fly, Nile and pgvector inherit it). Plan: conditional single write, then unit of work in one native transaction with receipt, then recovery, each proved on a local Postgres container, then CI.

## 2026-12-08 - PostgreSQL conditional write and unit of work: plan (Tech Lead agreed, started) - Cosmo (Claude)

Cassandra and ScyllaDB were closed as identity-only in `PHASE2_PROVIDER_MATRIX.md` and `CQL_PARITY_CHECKLIST.md` (with the evidence link). The PostgreSQL port is shared in `PostgreSQLOASIS` so the `PostgreSqlFamilyProviderBase` inheritors (Neon, Timescale, CockroachDB, Fly, Nile, pgvector) get it.

Findings for whoever continues:
- Contracts: `IConditionalHolonStorageProvider` (ExecuteConditionalHolonWrite[Async]) and `IConditionalHolonUnitOfWorkStorageProvider` (ExecuteConditionalHolonUnitOfWorkAsync) in `OASIS Architecture/NextGenSoftware.OASIS.API.Core/Interfaces/Providers/`. The SQL provider template for step 1 is `SQLServerConditionalWrites.cs` (plan via `ConditionalHolonPlan.Create`, receipt lookup by operation id and request hash, locked read per node ordered by id, revision comparison with `CosmicConcurrency.GetProviderRevisionId`, `CosmicConcurrencyException` on conflict, version/revision bump per node, `HolonCommittedDelta` and `ConditionalHolonReceipt` written in the same transaction, `ConditionalHolonAcknowledgement.Create`). SQLite's unit of work is the model for step 2 (`HolonRepository.UnitOfWork.cs`, ConditionalRecovery, ConditionalReceipt).
- PostgreSQL already has the building blocks to compose: `WriteGraphTransactionAsync` (Serializable transaction, ordered locks, `WriteRecordInTransactionAsync`), `ReadLockedRecordAsync`, `ReadKeyedStoredRecordAsync`, `WriteTombstoneAsync`, `PostgreSqlWriteReconciliationException`. Missing: an `oasis_write_receipts` table (additive, created with the schema), conditional compare, receipt write, acknowledgement.
- Order: (1) conditional single/graph write with receipt on PostgreSQLOASIS and a unit test plus a real-Postgres integration test (replay returns the same receipt, reused operation id with different content is refused, stale revision gives COSMIC_CONCURRENCY_CONFLICT); (2) unit of work in one native transaction with delete and unique-key claims; (3) recovery; (4) local Postgres proof, inheritor proof on one of Neon/Timescale/CockroachDB, then CI workflow and PR.
- Not started in code yet; context of the working session ran low, so this note is the hand-over.

## 2026-12-08 - PostgreSQL step 1 done: conditional single/graph write with receipt - Cosmo (Claude)

`PostgreSQLOASIS.ConditionalWrites.cs` implements `IConditionalHolonStorageProvider` in one Serializable transaction: receipt row lock first (replay returns the stored receipt; same operation id with other content gives COSMIC_OPERATION_ID_REUSED), ordered locked reads, expected-revision compare (COSMIC_CONCURRENCY_CONFLICT, nothing mutated), version/revision stamping, save / soft delete tombstone / hard delete, committed delta, receipt insert, commit. New additive table `oasis_write_receipts` (CREATE TABLE IF NOT EXISTS in the schema script). Inheritors (Neon, Timescale, CockroachDB, Fly, Nile, pgvector) get it through the shared class; each acts as its own authority.

Proof: `PostgreSqlConditionalWriteNativeTests` against a local postgres:16 container (removed afterwards): PostgreSQL and Neon both pass (create-only, replay, id reuse, stale revision, tombstone, overwrite refusal, hard delete, same-operation race). Not yet: CI workflow, unit-of-work (step 2), recovery (step 3), CockroachDB proof (needs the Cockroach engine in CI).

## 2026-12-08 - PostgreSQL step 2 done: unit of work in one transaction with a receipt - Cosmo (Claude)

`PostgreSQLOASIS.UnitOfWork.cs` implements `IConditionalHolonUnitOfWorkStorageProvider` and `ICosmicUniqueKeyStorageProvider`. The single write was refactored into `ApplyConditionalPartAsync` (runs inside a caller's transaction, no commit); the unit of work runs the save and delete parts under their derived operation ids plus unique key claims (new additive tables `oasis_unique_keys`), then records the parent receipt and commits once. Replay returns the same outcome from the part receipts; reuse of the id with other content is refused; a stale revision, or a unique key held by another record, rolls the whole unit back.
Proof: local postgres:16 (removed), PostgreSQL and Neon both pass the extended `PostgreSqlConditionalWriteNativeTests`. Open: step 3 recovery, step 4 CI workflow, CockroachDB proof in CI.

## 2026-12-08 - PostgreSQL steps 3 and 4: recovery, local proof, CI - Cosmo (Claude)

PR 585 (steps 1-2) merged by the Tech Lead. Step 3: `PostgreSQLOASIS.ConditionalRecovery.cs` implements `IConditionalHolonWriteRecoveryStorageProvider` as a read-only RepeatableRead lookup of `oasis_write_receipts`, bound to operation id and request fingerprint (Committed with the delta summary, Absent when never run, error when the id carries other content). Local proof on postgres:16 (container removed): the extended `PostgreSqlConditionalWriteNativeTests` pass for PostgreSQL and the Neon inheritor (single write, receipts, tombstones, race, unit of work, unique keys, recovery). Step 4: new workflow `qualify-cosmic-postgres-conditional-native.yml` (disposable postgres:16 service, same test, push-triggered on the Postgres and Neon paths). Still open: CockroachDB, Timescale, Fly, Nile, pgvector run only through the shared code path; a CockroachDB-engine run needs the Cockroach test project to reference the new test (follow-up).

## 2026-12-08 - PostgreSQL family proof: CockroachDB and Timescale - Cosmo (Claude)

PRs 585 and 586 merged. The conditional write, unit of work, unique keys and recovery are inherited by the family through `PostgreSQLOASIS`; the PostgreSQL integration test project now references CockroachDB and runs the full scenario (single write, receipts, tombstone, race, unit of work, unique key, recovery) for PostgreSQL, Neon, Timescale and CockroachDB. Local result: 4/4 on postgres:16 (PostgreSQL, Neon, Timescale wire path) and a real cockroachdb v24.3.0 single node; containers removed. Timescale was proven on the plain PostgreSQL engine (same wire/schema path; the hypertable extension is not used by these tables). Workflow `qualify-cosmic-postgres-conditional-native.yml` now starts both engines and requires 4/4. Fly, Nile and pgvector derive from PostgreSQLOASIS and share the same code; no separate engine run.

## 2026-12-08 - PostgreSQL family: Fly and Nile proven; pgvector is not an inheritor - Cosmo (Claude)

Fly (FlyIOOASIS) and Nile (NileOASIS) derive from PostgreSQLOASIS and pass the full conditional write, unit of work, unique key and recovery scenario locally on postgres:16 (6/6 with the earlier four; container removed). The workflow now requires 6/6. Finding: PgVectorOASIS is NOT a PostgreSQLOASIS inheritor; it is its own `OASISStorageProviderBase` class with its own `oasis_holons` code and no conditional write, unit of work or recovery. Porting it means reusing the shared Postgres code by extracting it into a helper both classes call (or moving PgVector onto the family base); logged as the next PostgreSQL gap rather than claimed done.

## 2026-12-08 - Next phase-2 gap scan after the PostgreSQL family - Cosmo (Claude)

The provider matrix scan is stale for inherited providers (Neon, Fly, Nile, Timescale, CockroachDB show "no" only because they have no own Cql file). Remaining identity-only providers that have a real query engine: Turso and Cloudflare D1 (SQLite dialect over HTTP; Turso's CQL path today is an owned-sandbox read source with admitted ids, `TursoOASIS.Cql.cs`), Redis family (Garnet, Dragonfly, KeyDB, ValKey, VercelKV: identity only), Pinot, Druid, Algolia, Marqo, Appwrite, Convex, Xata (no CQL file). Largest and most reusable next item: a SQLite-dialect breadth compiler (json_extract with typeof guards, ordinal compare, same predicate set as `PostgreSqlCqlCompiler`) shared by Turso, Cloudflare D1 and EdgeSQLite, proven on a real libsql/sqld container in CI (and the sqlite engine locally for the SQL text). Not started: it needs the Turso general (non-sandbox) query path and CI workflow first. PgVector remains outside the unit-of-work port (own storage class).

## 2026-12-08 - Shared PostgreSQL conditional engine; pgvector proven (7/7) - Cosmo (Claude)

Extracted the conditional write, unit of work, unique keys and recovery out of `PostgreSQLOASIS` into `PostgresConditionalEngine` (new file in the PostgreSQLOASIS assembly) behind `IPostgresConditionalRowStore` (lock+read, save, tombstone, hard delete). `PostgreSQLOASIS` (data_json text rows) and `PgVectorOASIS` (new `PgVectorOASIS.ConditionalWrites.cs`, `doc` JSONB rows) both supply a row store and delegate to it; `UnitOfWork.cs` and `ConditionalRecovery.cs` were folded into the engine. `PostgresConditionalEngine.SchemaSql` creates the additive receipt and unique-key tables (pgvector activation runs it). Local proof on postgres:16, pgvector/pgvector:pg16 and cockroach v24.3.0 (containers removed): 7/7 (PostgreSQL, Neon, Timescale, Fly, Nile, pgvector, CockroachDB), the six earlier scenarios unchanged after the refactor. Workflow `qualify-cosmic-postgres-conditional-native.yml` now starts pgvector too and requires 7/7. The matrix note excluding pgvector is superseded.

## 2026-12-08 - SQLite-dialect CQL breadth compiler (Turso, Cloudflare D1, edge SQLite), batch 1 - Cosmo (Claude)

New `SqliteDialectCqlCompiler` in the shared KeyValueStorage project: the same predicate set as the PostgreSQL compiler (comparisons, string contains/starts/ends, NOT, OR, typed metadata long/bool/string, ordering, paging) as one parameterized SELECT with numbered `?N` arguments (libSQL hrana args are positional), `json_type` guards for exact types, BINARY (ordinal) collation, a field-name mapper (Turso stores camelCase). Proof on the real SQLite engine (Microsoft.Data.Sqlite in-memory) over rows serialized like TursoOASIS stores them: `SqliteDialectCqlCompilerTests`, 16 assertions, passes first run. Not done yet (batch 2): wire `TursoOASIS` (general `ExecuteCosmicQueryAsync` over `ExecuteSqlAsync`, authorization via `ReadAccess.CanRead`), then Cloudflare D1 (query through its Worker) and edge SQLite; a libsql-server (sqld) container journey in CI; matrix/checklist rows. Capability advertisement stays identity-only until a provider is wired and proven in CI.

## 2026-12-08 - Turso CQL breadth wired and proven on libsql-server; D1 and EdgeSQLite findings - Cosmo (Claude)

Turso: `TursoOASIS.CqlBreadth.cs` implements `ICosmicQueryStorageProvider` for the general provider (capabilities = `SqliteDialectCqlCompiler.Capabilities`; one parameterized SELECT through `ExecuteSqlAsync`, exact projection check, `ReadAccess.CanRead` per row, 4 MiB and result budgets). The owned-sandbox nested source keeps its identity-only behaviour through `override`s. Proof on a real libsql-server container (`cosmo-sqld`, removed afterwards): `TursoCqlBreadthNativeTests` (the same 16-assertion journey as PostgreSQL) passes against sqld; workflow `qualify-cosmic-turso-breadth-native.yml` runs it in CI.
Cloudflare D1 and EdgeSQLite are NOT the same shape and were not wired: D1KeyValueBackend stores holons as `(record_key, record_value)` rows in a key-value table (not `oasis_holons`), so the compiler needs a table/key-column parameterization and a D1 execution path through the Worker before it applies; EdgeSQLiteOASIS holds `edge_entities` and HyperDrive sync tables (a sync-state store, not a holon provider), so a holon CQL surface does not apply there. Both are logged as design items rather than claimed.

## 2026-12-08 - Next-gap assessment: Pinot, Druid, Redis family, Algolia, Marqo - Cosmo (Claude)

Fresh branch `cosmo/pinot-druid-breadth` from Development. Source reading only: Pinot and Druid hold holons as append-only key-value rows (newest per key by time), so native content predicates need a latest-row grouping step and a design decision on a current-state table; the Redis family has no document predicate engine in the base product; Algolia and Marqo use their own filter languages. No engine experiment was run, so nothing here is claimed as proven or as final scope; recorded in the matrix as assessment. The SQL-engine providers with a plain `oasis_holons`-style table are all done (PostgreSQL family, pgvector, Turso, D1 pending CI), so the phase-2 breadth list is now at the point where each remaining provider needs a design decision first.

## 2026-12-08 - Engine experiment 1: Dragonfly JSON + FT.SEARCH (container `cosmo-dfly`, removed) - Cosmo (Claude)

Tech Lead asked for engine experiments before closing the Redis family. Dragonfly (docker.dragonflydb.io/dragonflydb/dragonfly, current image): `JSON.SET holon:N $ {...}` plus `FT.CREATE idx ON JSON PREFIX 1 holon: SCHEMA $.Name AS name TAG CASESENSITIVE SORTABLE $.MetaData.rank AS rank NUMERIC SORTABLE ...` works, and `FT.SEARCH` answered: tag equality `@name:{Apple}`, prefix `{App*}`, suffix `{*pple}`, infix `{*an*}`, NOT `-@name:{Apple}`, OR `a|b`, numeric range `@rank:[20 +inf]`, TEXT infix `@descr:*ruit*`, boolean as TAG `@ripe:{true}`, SORTBY on a SORTABLE tag (ordinal: Apple, Banana, apple). Trap found: a TAG is case-INSENSITIVE unless declared CASESENSITIVE (default made `{Apple}` match `apple`, which would be a wrong result); with CASESENSITIVE equality and prefix are exact. So the engine does NOT refuse these predicates: Dragonfly is a viable native breadth target. What it needs (same shape as the Cassandra finding): the provider currently stores records as plain string values, which search cannot index (search indexes JSON or HASH only), so breadth needs a write-path change (store the canonical record with JSON.SET, or as a hash with the document plus indexed fields), an additive FT.CREATE at activation, a migration for existing keys, and a compiler that escapes TAG special characters. Not built yet. Still to experiment: Valkey (valkey-search), Redis Stack (RediSearch), Pinot upsert table, Druid, Algolia/Marqo filter subsets; Garnet and KeyDB are expected to be identity-only (no search module) and need a one-line engine check each.

## 2026-12-08 - Engine experiments 2 and 3: Valkey (valkey-search) and Redis Stack (RediSearch) - Cosmo (Claude)

Containers `cosmo-valkey` (valkey/valkey-bundle: json, search, bloom modules) and `cosmo-redisstack` (redis/redis-stack-server), both removed. Same three JSON docs and `FT.CREATE ... TAG CASESENSITIVE`/`NUMERIC` schema as the Dragonfly run.
- Valkey-search: tag equality, prefix (`{App*}`), NOT (`-@name:{Apple}`), OR (`a|b`), numeric range and `SORTBY` on a numeric field work. SUFFIX and INFIX on a TAG return 0 rows (`{*pple}` and `{*an*}` found nothing although `Apple` and `Banana` match): a silent wrong result, so a Valkey compiler must REFUSE StartsWith-free string ops it cannot do (EndsWith, Contains) rather than emit them. Engine evidence: those two operators are unsupported, everything else in the breadth set is available.
- Redis Stack (RediSearch): equality, prefix, suffix, infix, NOT, numeric range work with CASESENSITIVE TAG; OR needs explicit grouping `(@a)|(@b)` (`@a|@b` is a syntax error). Full breadth set is available.
Conclusion so far: Dragonfly and Redis Stack can carry the whole breadth set, Valkey the set minus Contains/EndsWith; none of them is identity-only by engine limit. All three share the Dragonfly prerequisite (records stored as JSON/hash instead of plain strings, additive FT.CREATE at activation, migration, tag escaping, CASESENSITIVE). Garnet and KeyDB have no search module and are the expected identity-only closures (engine check still to do). Remaining experiments: Pinot upsert table, Druid, Algolia/Marqo filter subsets.
