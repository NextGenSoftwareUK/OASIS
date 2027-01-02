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

## 2026-12-08 - Redis-family search build: design constraint found - Cosmo (Claude)

Tech Lead asked for one shared FT.SEARCH compiler plus an additive JSON write path for Dragonfly, Valkey and Redis Stack. Constraint found while reading `RedisOASIS`: every record is stored through `PersistedPrivateKeyValueBackend` (mandatory encryption, "never accepts plaintext"), and the current native CQL only resolves bounded ids then reads and decrypts each record. A search index cannot index ciphertext, and writing a plaintext JSON copy of private holons would break the private-storage policy. Design chosen (safe default, no policy change): the JSON write path mirrors ONLY public, non-deleted holons (`IsPublic`) into a plaintext RedisJSON document under a separate prefix `<KeyPrefix>search/holon/<id:N>`; the encrypted canonical record stays authoritative and unchanged (additive, existing keys keep working); the index is created if missing at activation (`FT.CREATE ... ON JSON PREFIX`, TAG CASESENSITIVE for strings, NUMERIC for numbers, tags escaped); query results are resolved to ids by FT.SEARCH, then re-read from the encrypted canonical record and authorized by `ReadAccess` exactly like today, so a stale or tampered mirror cannot widen access. Private holons stay identity-only by design (search cannot see them). Valkey refuses EndsWith/Contains; Redis Stack needs grouped OR. If David/Tech Lead want private-holon search, that needs an explicit policy decision (searchable encryption or plaintext opt-in) and is not done here.

## 2026-12-08 - Redis-family FT.SEARCH breadth built and proven locally 3/3 - Cosmo (Claude)

Built `RediSearchCqlCompiler` (shared, engine feature flags), a `SyncSearchMirrorAsync` hook in `KeyValueStorageProviderBase` (called after the canonical write in save, soft delete and hard delete; default no-op), and `RedisOASIS.Search.cs` (`UseSearchMirror`, JSON mirror of public non-deleted holons, additive index creation, one-time backfill of existing public holons with a marker key, FT.SEARCH id selection, count check for unrepresentable data). `RedisOASIS.Cql.cs` re-reads each id from the encrypted canonical record, drops non-public or deleted ones, then orders (ordinal, null smallest, id tie-break) and pages. Test: `RedisSearchMirrorNativeTests` on real engines in local containers (labelled cosmo-s-*, removed): Dragonfly, Redis Stack and Valkey all pass, covering breadth, backfill of pre-existing public data, the Tech Lead's invariant (made private, soft-deleted and hard-deleted holons lose their mirror in the same write), a planted stale mirror for a private record not leaking, refusal of Valkey suffix/infix and of range comparisons, and CQL_QUERY_UNSUPPORTED_DATA for a 300-byte name. Findings fixed on the way: valkey-search does not index JSON string arrays (`$.m[*]`), so metadata tags are one separator-joined string on every engine; RediSearch LIMIT max is 10000; engine state survives a key change so reruns need FLUSHALL. CI workflow `qualify-cosmic-redis-search-native.yml` added (result pending). Not done: Garnet and KeyDB engine checks, Pinot upsert, Druid, Algolia/Marqo mapping. Open design note: facades (Dragonfly, ValKey) are not auto-enabled; opt-in via `UseSearchMirror` so existing activations are unchanged.

## 2026-12-08 - Garnet and KeyDB closed on engine evidence; PR 594 opened - Cosmo (Claude)

Engine check (containers `cosmo-garnet` ghcr.io/microsoft/garnet and `cosmo-keydb` eqalpha/keydb, removed): both answer `ERR unknown command` to `JSON.SET` and `FT.CREATE` (KeyDB: "unknown command `JSON.SET`", "unknown command `FT.CREATE`"; Garnet: "unknown command 'JSON.SET'", "unknown command 'FT.CREATE'"). No document store or search index exists in either engine, so GarnetOASIS and KeyDBOASIS stay identity-only (engine refusal, evidence recorded). Search mirror work is in PR 594 (CI workflow pending). Still to do: Pinot upsert and Druid engine experiments, Algolia and Marqo filter mapping. bin/obj (100 folders) and all cosmo-* containers removed.

## 2026-12-08 - Pinot upsert experiment: not completed - Cosmo (Claude)

`apachepinot/pinot` QuickStart `-type UPSERT_JSON_INDEX` (pinned digest from the existing Pinot workflow) exited on start (embedded Kafka process could not be launched: `Cannot run program` in the container), so no upsert query was run. Pinot upsert is a REALTIME-table feature fed by a stream (Kafka); the Pinot provider writes one-row OFFLINE segments through `ingestFromFile`, which does not feed an upsert table, so a current-state Pinot design needs a stream ingestion path (a design change, not a compiler change). Status: Pinot NOT closed and NOT built; evidence is the failed quickstart plus the provider's write path. Druid, Algolia and Marqo remain unexperimented. Container removed.

## 2026-12-08 - CI state and Druid assessment - Cosmo (Claude)

CI: PR 592 D1 Miniflare run 48196416022 is still `queued` (runner backlog), not red. The Redis search workflow cannot be dispatched until it exists on Development (PR 594 merge); it fires on push to Development by path. Druid: not run. Reading `DruidKeyValueBackend`: rows are `{__time,k,v,d,s}` with `v` the whole record (encrypted for private records), newest per key via `LATEST_BY(...,__time)`. A native predicate is expressible in Druid SQL (`JSON_VALUE` over the latest `v` after a GROUP BY k subquery), but, as with Redis, only for a plaintext public-holon datasource (private `v` is ciphertext), and the engine fixture (ZooKeeper, coordinator, overlord, broker, historical) plus a second public datasource is a design batch, not a quick experiment. Status: Druid NOT closed, NOT built, NOT experimentally verified. Algolia and Marqo mapping still to do. Nothing for David.

## 2026-12-08 - Algolia and Marqo filter mapping (docs) - Cosmo (Claude)

Mapped from vendor documentation (not engine-verified; Algolia needs David's owned application, already listed in ACTIONS-FOR-DAVID.md): see PHASE2_PROVIDER_MATRIX.md. Key trap found: Algolia facet values are case-insensitive, so string equality would return wrong rows and must be refused. Druid fixture note: the existing Druid CI uses the Apache tarball with `bin/start-druid -m 8g` (not a container), so a Druid public-datasource proof has to run in `druid-native-storage.yml`-style CI, not on this PC. Redis search workflow run 48205687768 on Development still queued. Next: Druid public-datasource design as its own PR, then Pinot.

## 2026-12-08 - Druid: records are plaintext, so no public mirror needed; typing probe in CI - Cosmo (Claude)

Correction to the earlier Druid note: `DruidOASIS` passes its raw `DruidKeyValueBackend` to `KeyValueStorageProviderBase` (no private-encryption wrapper), so `v` is plaintext canonical JSON and the Redis-style public mirror is NOT needed; the predicate can run on the latest row per key (`LATEST_BY(v,__time)` grouped by `k`, then `JSON_VALUE`), authorised afterwards by `ReadAccess` as today. Open question is typing: Druid `JSON_VALUE` returns strings and may coerce, so a long path could match a string or a double. `Scripts/TestHosts/druid_cql_probe.py` plus `.github/workflows/druid-cql-probe.yml` (push-triggered on `cosmo/druid-breadth`, real Druid 39.0.0 as in druid-native-storage.yml, nothing on this PC) ingests four documents and prints how equality, LIKE, STRPOS, RETURNING BIGINT, JSON_QUERY on scalars and latest-row grouping behave. The compiler follows from that output. Marqo and Pinot providers should be checked for the same plaintext property.

Marqo and Pinot also pass a raw backend to `KeyValueStorageProviderBase` (no private wrapper), so their records are plaintext too. Marqo stores the record as one opaque string field `v` (unstructured index, no_model), so a filter cannot look inside it: breadth there needs the write path to also store flat typed fields (name, metadata scalars) beside `v`. Pinot's one-row OFFLINE segments keep `v` as a STRING column; a predicate can use `JSON_EXTRACT_SCALAR` over the latest row per key (LASTWITHTIME), which needs no stream ingestion, so the earlier "upsert needs Kafka" conclusion applies only to the Pinot upsert route, not to a latest-row query; that needs its own probe. Order of work: Druid compiler from the CI probe output, then a Pinot probe, then Marqo flat fields.

## 2026-12-08 - Pinot typing probe added - Cosmo (Claude)

`Scripts/TestHosts/pinot_cql_probe.py` and `.github/workflows/pinot-cql-probe.yml` (push-triggered on `cosmo/druid-breadth`, real Pinot at the digest the existing workflow pins, `QuickStart -type EMPTY`, nothing on this PC) write five one-row segments (one key overwritten) and print how `JSON_EXTRACT_SCALAR` over the `LASTWITHTIME` latest row handles equality, case, LIKE, REGEXP_LIKE, STRPOS, long/double/string-number/boolean typing and missing paths. Both probes (Druid, Pinot) and the Redis search and D1 runs are queued behind the runner backlog; compilers follow the printed output.

## 2026-12-08 - CI results: Redis search green, D1 first run found my test leak - Cosmo (Claude)

`qualify-cosmic-redis-search-native.yml` run 48205687768 on Development (after PR 594 merged): success, i.e. Dragonfly, Redis Stack and Valkey each passed `RedisSearchMirrorNativeTests` in CI. D1 run 48196416022 (PR 592) failed only the independent emptiness check ("Independent D1 native tables are not empty"): both D1 tests passed (`NATIVE_CQL_PASSED`) but my breadth test did not delete its holons. Fixed in `e91aa737c7` (purge in `finally`), re-dispatched as run 48223595206 (queued). Druid probe 48207737274 and Pinot probe 48210463140 are queued.

## 2026-12-09 - Probe round 1 results and round 2 - Cosmo (Claude)

D1 re-run 48223595206 (PR 592): success. Druid probe 48207737274 and Pinot probe 48210463140 ran but my probe SQL was wrong, so round 1 gave engine rules, not typing answers: Druid refuses `ORDER BY` on a non-time column of a plain table scan (ordering/paging must happen in C# after the re-read), `TYPEOF` does not exist for numerics, and `JSON_VALUE` over the plain string column `v` returned nothing, so `PARSE_JSON(v)` is needed first. Pinot's single-stage engine refuses nested queries ("Nested query is not supported without gapfill"), so latest-row-then-filter needs the multi-stage engine (`useMultistageEngine=true`) or a HAVING form. Both probes were rewritten (Druid: PARSE_JSON, no ORDER BY; Pinot: each query in single- and multi-stage plus a HAVING form) and pushed to re-run. Weekly usage 74% (ceiling 85%, stop starting new items at 84%).

## 2026-12-09 - Probe round 2 results (Druid usable, Pinot setup race) - Cosmo (Claude)

Druid 39 (run 48260622333), `JSON_VALUE(PARSE_JSON(v),path)` over the latest row: string equality is exact and case-sensitive (`Apple` matched only k1), `LIKE 'App%'` is case-sensitive, `STRPOS` finds contains; the grouped `LATEST_BY` subquery with a JSON filter works. TYPING TRAPS (all would give wrong rows if used naively): `RETURNING BIGINT = 10` matched the double 10.5 (truncation) and the string "10" (coercion); a boolean `true` did not match the text 'true' while the string "true" did (`ripe_true_text` returned only k3), so JSON_VALUE text cannot distinguish types. `JSON_QUERY(PARSE_JSON(v),path)` returns scalars as text ("0","10","10.5"); whether it keeps quotes for strings and `true` for booleans is untested, and `LIKE ... ESCAPE` with a backslash failed ("Index 0 out of bounds"). Round 3 adds JSON_QUERY on string/bool/numeric-string, JSON_VALUE of a boolean, SUBSTRING prefix and `ESCAPE '!'`. Pinot round 2 (run 48260622210) failed before any query: table creation raced server registration ("No instance found with tag DefaultTenant_OFFLINE"); probe now retries table creation and waits for the broker. No compiler is written until a typed discriminator is proven; a numeric/bool predicate that cannot be made exact will be refused, not approximated.

## 2026-12-09 - Probe round 3: Druid exact typing found; Pinot needs a two-query shape - Cosmo (Claude)

Druid (run 48264161633): `JSON_QUERY(PARSE_JSON(v),path)` returns RAW JSON text: strings keep their quotes (`"t0"`, `"10"`, `"true"`), numbers and booleans are bare (`10`, `true`), a missing path is NULL. That is an exact type discriminator, so the Druid compiler is: string = `JSON_VALUE(..)=lit AND JSON_QUERY(..) LIKE '"%'` (case-sensitive, proven), long = `REGEXP_LIKE(JSON_QUERY(..),'^-?[0-9]{1,18}$')` plus numeric comparison, bool = `JSON_QUERY(..)='true'|'false'`. `LIKE ... ESCAPE '!'` and `SUBSTRING` prefix work; `STRPOS` handles contains. `TYPEOF` is unavailable and `RETURNING BIGINT` coerces strings and truncates doubles, so neither is used. Pinot (run 48264161594): the table race is fixed but `JSON_EXTRACT_SCALAR` is "Unsupported function" after a `LASTWITHTIME` aggregation in both the multi-stage engine and HAVING. New shape probed in round 4: filter RAW rows with the predicate (non-nested), and separately query the latest `s` per key (`LASTWITHTIME(s,ts)`); a key matches only when a matching raw row's `s` equals its latest `s`, done in C#. Round 4 also probes typing candidates (`JSON` extract type, parent-object text, `JSON_PATH_STRING`). Druid compiler is next.

## 2026-12-09 - Druid CQL breadth built (CI proof pending) - Cosmo (Claude)

Built `DruidSqlCqlCompiler` (shared; typing via `JSON_QUERY` raw JSON text per the probe, validated inlined literals, LIKE with `ESCAPE '!'`, STRPOS contains, REGEXP_LIKE long guard, no coercing `RETURNING`), `DruidOASIS.CqlBreadth.cs` (one SELECT over `LATEST_BY` per catalogue key, then decode, key check, ReadAccess, soft-delete filter, ordinal ordering and paging in C#), a backend `QueryRowsAsync`, `DruidCqlBreadthNativeTests` (includes the typing traps: string "10" vs long 10, double 10.5 vs long, string "true" vs bool, `_` and `%` literals, tombstone) and `druid-cql-breadth-native.yml` (real Druid 39 in CI). Everything compiles; NOT yet run on Druid, so not claimed as working until the CI run is green. Refused by capability: range comparisons on strings, nested metadata paths with non-identifier keys, empty string operands, long literals beyond 18 digits. Weekly usage ~76% (stop 84%).

## 2026-12-09 - PAUSED at Tech Lead's usage hold (weekly 80%, resume after Sunday reset) - Cosmo (Claude)

Where I stopped. Branch `cosmo/druid-breadth` (head 5bceac6e9d plus this note): Druid native CQL breadth is built (`DruidSqlCqlCompiler`, `DruidOASIS.CqlBreadth.cs`, `DruidCqlBreadthNativeTests`, `druid-cql-breadth-native.yml`) but NOT yet proven; CI run 48279397913 (workflow_dispatch) was queued. No Druid PR is open: open it only after that run is green; if red, read the failing query output and adjust the compiler. Pinot probe round 4 (run 48270861154, queued) decides the Pinot design (filter raw rows with JSON_EXTRACT_SCALAR, then compare each match's `s` to the latest `s` per key in C#). Marqo needs flat typed fields written beside `v` (design only). Open PRs: 592 (D1 breadth; run 48223595206 green, awaiting Tech Lead merge), 596 (Algolia/Marqo mapping docs). Merged: 593, 594 (Redis search, CI green). Nothing waiting on David. No containers or temp files left.

## 2026-12-09 - Druid CI run 1 failed (compiler bug, fixed); Pinot round 4 read - Cosmo (Claude)

Hold lifted (ceiling 85%, stop 84%; weekly 83%). Druid run 48279397913: real Druid rejected `LIKE` on `JSON_QUERY` output: "Cannot apply 'LIKE' to arguments of type LIKE(<COMPLEX<JSON>>, <CHAR(2)>)". `JSON_QUERY` returns COMPLEX<JSON>, so the compiler now casts it (`CAST(JSON_QUERY(..) AS VARCHAR)`) before LIKE and REGEXP_LIKE; re-dispatched. Pinot round 4 (run 48270861154): the raw-row shape works: `JSON_EXTRACT_SCALAR(v,path,'STRING','__missing__')` equality is case-sensitive, LIKE, SUBSTR, STRPOS and REGEXP_LIKE work, and `LASTWITHTIME(s,ts,'STRING')` per key returns the latest sequence, so "matching raw row whose `s` equals the key's latest `s`" is an exact latest-row filter. Typing gap: the STRING extract cannot tell string "10" from number 10 (both "10") and `JSON`-type extract is the same; the parent-object extract (`$.MetaData` as STRING) keeps raw JSON (`"n10":10` vs `"n10":"10"`) so a type guard needs a REGEXP_LIKE over that text, which depends on the serializer's compact format (it printed compact, no spaces). `JSON_FORMAT/JSON_PATH_STRING` fail. Pinot compiler not written yet; I stop at the 84% line.

## 2026-12-09 - STOPPED at the 88% weekly hard stop - Cosmo (Claude)

Resume point after the Sunday reset: (1) read Druid breadth run 48408628836 (VARCHAR-cast fix, head 153c661890 on `cosmo/druid-breadth`); green -> open the Druid PR, red -> read the failing query in the log and adjust `DruidSqlCqlCompiler`. (2) Pinot compiler: filter raw rows with `JSON_EXTRACT_SCALAR(v,path,'STRING','__missing__')`, then keep rows whose `s` equals the key's `LASTWITHTIME(s,ts)`; type guard via REGEXP_LIKE over the `$.MetaData` parent text (compact JSON). (3) Marqo flat typed fields. Open PRs: 592 (D1, green), 596 (docs). Nothing waiting on David; no containers or temp files left.

## 2026-12-10 - Druid run 2 failed again; probing string-typed JSON_QUERY candidates - Cosmo (Claude)

Ceiling lifted by David for the weekend. Druid run 48408628836: `CAST(JSON_QUERY(..) AS VARCHAR)` is refused ("Cast function cannot convert value of type COMPLEX<json> to type VARCHAR"). The earlier probe only SELECTed `JSON_QUERY`, it never filtered on it, so the typing guard was never engine-tested. Probe pushed (364282f782) with candidates: `TO_JSON_STRING(JSON_QUERY(..))` under LIKE, REGEXP_LIKE and equality, missing path, parent object, and `JSON_VALUE(.. RETURNING VARCHAR)`. Probe run 49083976330 dispatched. Next: pick the working form, change `DruidSqlCqlCompiler.Raw`/`Parents`, re-dispatch the breadth workflow.

## 2026-12-13 - Druid typing fixed (TO_JSON_STRING); Pinot compiler built - Cosmo (Claude)

Druid probe 49083976330: `TO_JSON_STRING(JSON_QUERY(PARSE_JSON(v),path))` is a VARCHAR that works under LIKE, REGEXP_LIKE and equality (strings keep quotes, 10.5 fails the long regex, string "true" differs from boolean true, missing path is NULL), so `DruidSqlCqlCompiler` now uses it; breadth workflow re-dispatched. Pinot: `PinotSqlCqlCompiler` (Id, Name and Description equality and string operations via case-sensitive REGEXP_LIKE with every literal character escaped because Pinot LIKE is case-insensitive; metadata string equality only, refusing literals that could be a JSON number, boolean or null; long and boolean metadata refused because the STRING extract cannot tell "10" from 10), two queries (raw matching rows and the latest `s`/`d` per key, keep rows whose `s` is the latest and live), `PinotOASIS.CqlBreadth.cs`, `PinotCqlBreadthNativeTests` (includes a rewrite check) and `pinot-cql-breadth-native.yml` on branch `cosmo/pinot-breadth`. Compiles; CI proof pending.

## 2026-12-13 - Marqo native CQL breadth built (CI proof pending) - Cosmo (Claude)

PR 596 retitled to cover Druid breadth; PR 620 notes it stacks on 596. Marqo (branch `cosmo/marqo-breadth2`, cut from the Pinot branch): `MarqoFilterCqlCompiler` plus write-time flat fields (`h`, `i`, `nh`/`np`, `dh`/`dp`, `mh_*`, `ml_*`, `mb_*`, `q`), `MarqoOASIS.CqlBreadth.cs` (flag check `h:1 AND q:0`, one filtered search, catalogue/ReadAccess/tombstone checks, ordering and paging in C#), `MarqoCqlBreadthNativeTests` and `marqo-cql-breadth-native.yml`. String equality uses lowercase UTF-16 hex tokens prefixed `x` (Marqo string filters are case-insensitive), StartsWith uses stored hex prefix tokens up to 32 chars, longs and booleans use typed fields (exact), Contains/EndsWith and string ranges are refused. Longs beyond 2^53 flag `q:0`, which fails queries with CQL_QUERY_UNSUPPORTED_DATA. Records written before this change lack the fields (re-save to backfill). Unproven: grouped parentheses, `[* TO n]` ranges, `NOT (...)` in the Marqo filter DSL: CI decides.

## 2026-12-13 - Marqo filter probe read; Druid/Pinot test expectations corrected - Cosmo (Claude)

Marqo probe (run 49125897805, flat typed fields beside `v`): integer and boolean filters are exact (`r:10`, `r:[10 TO *]`, `r:-5`, `b:true`, `b:false`; `NOT` and `AND`/`OR` work, a missing field never matches `b:true`). String field filters are case-INSENSITIVE and token based: `n:(Apple)` matched both "Apple" and "apple"; a space needs `\ ` escaping (`g:(a\ b)` matched only "a b"; hyphen and `_`/`%` escaped literals match exactly), quoted phrases and `*` wildcards do not parse/match. So Marqo can compile exactly: Id (hashed key), long and bool metadata (typed flat fields), and string equality only as a superset that C# re-verifies against the plaintext canonical record, never under NOT (a case-insensitive set would wrongly drop rows). Marqo write path (flat fields `n`, `m_*`) and compiler are next.
Druid run 49125826194 failed only on a wrong test expectation: `ripe != true` matches only boolean false, the same as the SQLite compiler (typed, missing excluded), so the test now expects Banana only. Pinot run 49125829360: the "tenth" string metadata belongs to Apple, test corrected. Both re-dispatched (49128017920 Druid, 49128020981 Pinot).

## 2026-12-13 - Zilliz native CQL built after the Tech Lead's schema decision (CI proof pending) - Cosmo (Claude)

Branch `cosmo/zilliz-breadth` (stacked on cosmo/marqo-breadth2). Holon collections may carry a JSON field `doc_json` (copy of the record written on every upsert); `EnsureCollection` accepts 6 or 7 fields (7th must be JSON) and sets the capability. `ZillizFilterCqlCompiler` compiles Id, Name/Description equality and like (Contains/StartsWith/EndsWith, `%`/`_` escaped, backslash and quote refused in patterns), metadata string equality, bool equality, long EQUALITY only (Milvus compares JSON ints and floats together, so long ranges and not-equal cannot be typed exactly and are refused), AND/OR/NOT, membership; the catalogue ids go in an `id in [...]` clause; ordering and paging in C#. Collections without `doc_json` stay identity-only (CQL_CAPABILITY_UNSUPPORTED on content predicates). New: `ZillizCqlBreadthNativeTests`, `Scripts/TestHosts/run_zilliz_cql.py` (owned Milvus container, 7-field holon collection) and `zilliz-cql-breadth-native.yml`. ACTIONS-FOR-DAVID entry updated to "decided". Unproven in the engine: JSON `like`, `not (...)` with missing paths, int/string typing of `==`; CI decides.

## 2026-12-13 - Zilliz native CQL proven on Milvus - Cosmo (Claude)

Run 49203015794 green (PR 628). First run failed only on a literal `%` in a `like` pattern (Milvus returned nothing), so patterns containing `%` are now refused; the test also gained a "DamXson" decoy proving `_` is escaped. Run 2 passed the test but failed an artifact-path step (receipt folder name), fixed in 14a67f5e95. Phase-2 breadth for Druid (PR 596), Pinot (620), Marqo (621) and Zilliz (628) is proven and stacked for merge in that order; open items: gitleaks findings in other agents' files (7, listed to the Tech Lead), baseline coverage (Tess), hosted-only providers waiting on accounts (ACTIONS-FOR-DAVID).

## 2026-12-14 - No silent skips for retained-catalogue native tests - Cosmo (Claude)

Tech Lead asked for the Aptos `RetainedNativeCatalogueRunsSharedManagerThreeAndTwo` fix; the same `Assert.Inconclusive("Explicit retained ...")` guard existed at 36 sites in 36 test files (Aptos, Algorand, Ritual, Bitcoin, Cardano, Stellar, TON, Web3Core, XRPL, MinIO and others). Every site now fails with `Assert.Fail` when its opt-in is absent and carries `TestCategory("NativeEngineFixture")`, which the coverage workflow already excludes from default runs (`--filter "TestCategory!=NativeEngineFixture"`). Aptos project builds. Other projects were edited mechanically and not individually compiled (one-line `Assert.Inconclusive` to `Assert.Fail` swaps plus an attribute); CI compiles them.

## 2026-12-21 - Mongo conditional write failure now names its cause; legacy avatar revision analysis - Cosmo (Claude)

Bug from OPORTAL (My Avatar "A persisted profile revision is required"; Data popup "Mongo conditional native admission failed"). Done: `ExecuteConcreteConditionalOwnerAsync` now puts the failing phase and exception type into `OASISResult.Message` (and the text of an `ArgumentException`, OASIS's own validators only; driver/server errors stay type+code), instead of the generic sentence, with a unit test (null request -> "failed at validate-write: ArgumentNullException ... request"). Open: the avatar revision itself. `SelfAvatarProfileController.GetProfile` builds `AvatarProfileRevision(avatar.Version, avatar.VersionId)`, which throws for rows with `VersionId == Guid.Empty`. `AvatarManager.CreateProfileRequestContextAsync` (Core submodule) loads the rows with no stamping step, and `HolonManager-Private.Helpers` only assigns `VersionId` on a save. A correct fix needs a design call in Core (what the profile PATCH accepts as the expected revision of an unversioned legacy row, and how history/receipts treat the first stamped version: `HolonCommittedDelta`, `MongoNativeHolonHistory`), plus a Core-submodule commit; not a controller fallback. Any live-data migration waits for David's yes.

## 2026-12-21 - Legacy avatar revision: explicit unversioned state - Cosmo (Claude)

Built the Tech Lead's design. Core (OASIS-API-Core PR 44, branch cosmo/unversioned-profile-revision): `AvatarProfileRevision` accepts exactly (0, Guid.Empty) as the unversioned marker, adds `From`, `Matches`, `NextVersion`, `PreviousVersionIdForNextSave`, and still rejects other invalid pairs. Parent PR: Mongo, Neo4j and SQLite profile writers compare through `Matches` and stamp Version 1 with empty PreviousVersionId for an unversioned row; the WEB4 `GET /api/avatar/profile` returns the marker instead of throwing; doc `Docs/Devs/API Documentation/WEB4 OASIS API/Avatar-Profile-Revision.md`. Tests: Core unit tests 9/9 pass; SQLite integration test (real embedded engine, unversioned row edits once then conflicts, Version 1, PreviousVersionId empty) passes. Not run locally: Mongo and Neo4j engine tests (CI/Docker rule); their change is the same compare-and-next-version swap. Deviation from the brief: a row with Version 0 and a real VersionId stays a concrete revision (only empty VersionId or negative Version is unversioned). Known limit: a stored negative Version would still fail the Mongo history read before the patch; nothing was found with negative versions. No API surface changed in shape (REST route and JSON fields are the same, only the unversioned value is now returned); no gRPC/GraphQL/SDK method mentions it; Postman and MCP route catalogues need no change. No live data touched.

## 23 December 2026 - audit batch 9 (findings 12, 34, 59) - Cosmo (Claude)

- Core PR 58 and OASIS PR 734 (branch cosmo/audit-batch9): Mongo child graphs read one level per query, batch reads by id and by parent, cached reflection, one serialisation per cached row.
- Not built or run locally (no local builds); waiting on CI.
- Still open: batched ancestor loads for visibility (CORE-8), PostgreSQL batch reads, finding 42.

## 2026-12-23 — Audit batch 17 and fixes (Cosmo (Claude))

- Batch 17 opened as [OASIS PR 775](https://github.com/NextGenSoftwareUK/OASIS/pull/775) and [Core PR 75](https://github.com/NextGenSoftwareUK/OASIS-API-Core/pull/75) (merge Core first): generated test inventory (57), shared WEB7-10 host library (71), one list of manager-owned record types with push subscriptions now protected (72), solution check and vendored-library record (73, 75). Local, on the merged tree: Core 6390 passed/5 skipped, WebHost 7 unit + 1 integration, SubscriptionServiceAdapters 77, WEB7-10, harness and CQL demo build.
- Fixed a race in eight native restart runners (a descriptor closing while being listed failed the Dragonfly restart check).
- Merged Development into PR 676 (WEB6 pin had fallen behind) and PR 592.
- Open: WEB5 copies and Program.cs consolidation (71); merging the duplicate ONODE test projects (24, waits for PR 713); WEB6 HolonA2AStore still repeats the entity-type key (72).

## 2026-12-24 — Batch 17 follow-ups (Cosmo (Claude))

- Audit 24: [OASIS PR 783](https://github.com/NextGenSoftwareUK/OASIS/pull/783) merges the duplicate ONODE WebAPI test projects. Counts before and after: unit 2517/2517, integration 90/90. Merged unit run: 2365 passed, 168 skipped, 0 failed. Integration tests are left to CI.
- Batch 9 (audit 12): PostgreSQL batch holon reads pushed to `cosmo/audit-batch9`; compiled, native test left to CI.
- PR 775 now uses the existing `Scripts/check_solution_coverage.py` instead of a second check.
- Open: 168 skipped ONODE WebAPI unit tests; the ONODE Core and WebAPI TestHarness duplicate projects (audit 24); WEB5 copies and Program.cs consolidation (71); WEB6 HolonA2AStore entity-type key (72).

- 2026-12-24, Cosmo (Claude): the ONODE harness duplicates are merged too (PR 783): identical Core harness copy deleted; the OIDC/webhook harness is WebAPI.ScenarioHarness, now in the solution and building. Audit 24 has nothing left open once 783 merges.

## 2026-12-24 — Skipped ONODE WebAPI tests and batched parent loads (Cosmo (Claude), build still queued)

168 skipped unit tests, grouped by what each needs:
- MongoDB replica set only (subscription tests, plus one Stripe sandbox each in two classes): moving to the integration project, where they fail without the engine. 8 of them ran in no workflow before.
- Provider native HTTP tests (about 46): MongoDB, live public endpoints and a source file under LocalState; CI runs only Hedera, EOSIO and TON.
- Prepared public batch review (41): needs an export that is not in the repository.
- Reviewed public Mongo HTTP (12): run by the qualify-*-web4 workflows.
- Garden and places (2): raw collections, replaced by holons in PR 774.
- The rest: single-provider or hosted probes behind their own settings.

Parent loads (CORE-8): a priced request pays one tariff per routed read, so it keeps one read per parent; only unpriced requests read a level in one batch. The charge is unchanged.

- 2026-12-24, Cosmo (Claude): local builds paused, so the skipped-test move (PR 799) and batched parent loads (Core PR 80, PR 798) are up as drafts, not built locally; CI is the check.
- 2026-12-24, Cosmo (Claude): PR 799 now also has the prepared public batch review as a TestHarness command (`review-prepared-batch`) instead of 41 skipped tests, and the 12 reviewed public Mongo tests in the integration project. Not built locally; six CI checks were red at 13:46 with 21 still running, all apparently inherited from Development (concurrency group: PRs 773/781/824; ledger compile: 781; MongoDB concurrent save: 807, now via 831; YamlDotNet: 709). PR 775's database lanes passed except that MongoDB test; it waits for PR 831, then update and rerun that lane.
- 2026-12-24, Cosmo (Claude): PR 799's coverage job ran 7 retained Sui/TRON runtime tests it cannot serve; coverage and the usage protocol workflow now exclude them as ci-cd does (48cce5e4a7, CI result not yet read). Its other coverage failures (STAR sign-in 9, Blockscout live 1) are outside this change.
- 2026-12-24, Cosmo (Claude): on 48cce5e4a7 the coverage job no longer fails in the ONODE integration project. Still red there: STAR sign-in tests (with Tess) and BlockscoutOASIS Live_explorer_activates_and_returns_mainnet_block_one, where the public explorer answers 403 to the CI runner (provider area, open).

## 25 December 2026: typed metadata filters on more providers (Cosmo (Claude))

- Branch `cosmo/phase2-next`, stacked on PR 775, one commit per provider: DynamoDB, SurrealDB, ArcadeDB, RavenDB, Elasticsearch, OpenSearch. Each filters text, whole-number and true/false metadata in the store's own query language. Head 9022382bb4.
- Real engines on GitHub: DynamoDB green (run 51762819163, DynamoDB 9/11). SurrealDB running (run 51763208740). The other four are not yet run. Nothing was built on the PC.
- The matrix is updated per provider only after its run is green. Items written before this need a re-save before content queries.
- Open: draft PR not opened (the app's auto mode blocked the command that would have created it). Redis, Cassandra, ScyllaDB, Typesense and Meilisearch stay at 2/11: refused by each store's design.

## 25 December 2026, about 05:30: PR 831 follow-up and engine results (Cosmo (Claude))

- Development (after PR 831) merged into PR 775 (b286ebfb68, Core PR 75 at 6b858b2a7d) and PR 799 (c5e4d9ddc0); WEB7 to WEB10 keep the shared JwtMiddleware, with authorization after the API key gate.
- `The OASIS.sln` on Development lists project files that do not exist (8 entries); removed on both PR branches.
- SurrealDB metadata filters passed on the real engine (run 51763208740): 11/11. DynamoDB 9/11. ArcadeDB run 51770280763 started.
- Still open: PR 775 MongoDB check (queued at 05:25), then RavenDB, Elasticsearch and OpenSearch runs.

## 25 December 2026, about 06:10: Qdrant and Milvus content queries (Cosmo (Claude))

- On `cosmo/phase2-next`: Qdrant (7429a74510) and Milvus (1eace41793) now filter names and typed metadata natively. Qdrant refuses Contains, starts/ends-with, ordering and number ranges; Milvus refuses ordering.
- Milvus rollout: older provider builds require exactly six fields, so deploy everywhere before adding the `cql` field to a collection.
- Queued on real engines: ArcadeDB, RavenDB, Elasticsearch, OpenSearch, Qdrant, Milvus (run 51774047600). PR 775 MongoDB check still queued at 05:57.
- Not done: Chroma and LanceDB (no exact native NOT or not assessed), Supabase and PocketBase (need hosted schema changes).

## 25 December 2026, about 06:45: LanceDB content queries and review (Cosmo (Claude))

- LanceDB now filters names and typed metadata natively on `cosmo/phase2-next` (952c1d7a50): a content row beside each record, same table schema. A code review found one outdated Elasticsearch unit test, now fixed.
- At 06:37 all engine runs (LanceDB and Milvus run 51778343026) and PR 775's MongoDB check were still queued.
- PR 775 Solution Integrity fails only because the Core pointer is not on Core's Development until Core PR 75 merges.

## 25 December 2026, about 08:25: engine results for phase 2 (Cosmo (Claude))

- Green on real engines: ArcadeDB 11/11 (51770280763), RavenDB 9/11 (51774033240), Elasticsearch 11/11 (51774035971), OpenSearch 11/11 (51774041273), Qdrant 7/11 (51774044448). With SurrealDB 11/11 and DynamoDB 9/11 from earlier.
- Still queued: LanceDB and Milvus (51778343026), PR 799 rerun (51766227283). PR 775 MongoDB is green at b286ebfb68.
- The new unit tests and test harnesses on `cosmo/phase2-next` have not run yet: the branch has no pull request.

## 25 December 2026, about 09:15: Milvus proven; LanceDB test fixed (Cosmo (Claude))

- Milvus content queries passed on the real engine (run 51778343026, Milvus job): 10/11.
- LanceDB failed in the same run on a test bug (culture-sensitive StartsWith/EndsWith, which CQL refuses); fixed and re-queued as run 51797204837.
- The provider breadth workflows now also run unit tests and build the harnesses; those runs are queued. PR 799 MongoDB check still queued.

## 25 December 2026, about 10:50: LanceDB proven; Chroma content queries written (Cosmo (Claude))

- LanceDB passed on the real engine (run 51797204837): 10/11.
- The six provider breadth runs passed again with their unit tests and harness builds. PR 799 MongoDB is green at c5e4d9ddc0; the rest of its CI is queued.
- Chroma now filters names and typed metadata natively (36b049f0e2 on `cosmo/phase2-next`). Not yet compiled or proven: run 51807565966 is queued.

## 25 December 2026: STAR Omniverse save fault; PR 799 merge (Cosmo (Claude))

- Fault found by Tess (CI 51784906012): STAR could not save on a fresh store, because Core rebuilds its staged copy from JSON and STAR's dimension classes have no parameterless constructor. Fixed for any holon type (OASIS-API-Core#96, OASIS#852). Live WEB5's Core f759a795ca has the same code.
- `Development` merged into PR 799 (96437a9ffc); two stale ONODE test paths corrected.
- Open: neither is built or proven yet; CI pending. Merge Core#96 before OASIS#852.

## 25 December 2026, about 12:05: Chroma proven (Cosmo (Claude))

- Chroma content filtering passed on the real engine (run 51807565966): 7/11. Every provider that can be worked without an owner schema step has now been taken up.
- CI for PRs 799 and 852 is queued.

## 25 December 2026: one entity-type key (audit 72) (Cosmo (Claude))

- Core and WEB6 now share `SystemHolonKeys.EntityType`, pushed with `[skip ci]` to `cosmo/entity-type-key` in OASIS-API-Core and OASIS-WEB6. Not built.
- Open: no pull request or pin change yet (GitHub runners are short); land Core first, then WEB6, then the pins.

## 25 December 2026, about 13:05: STAR fix was on stale Core; corrected (Cosmo (Claude))

- OASIS#852's build failed because the Core submodule here fetches only `main`, so the `origin/Development` the fix was branched from was stale. Real Core Development (580dfed493) merged into Core#96; #852 repinned (5a8dd1f83f). CI pending; Solution Integrity stays red until Core#96 merges.
- Audit 72 was already fixed on Development (`OwnedRecordTypes.EntityTypeKey`): my Core branch is deleted; WEB6 `cosmo/entity-type-key` (ab5bffb2be, no PR) points at that constant.

## 25 December 2026, about 15:00: handover state (Cosmo (Claude))

- `cosmo/phase2-next` (all pushed; no PR, auto mode blocked creating it, so only David can allow that): phase 2b metadata and content queries, proven on real engines, see the matrix on that branch. It includes PR 775's merged work and needs `Development` brought in before a PR.
- OASIS#852 + OASIS-API-Core#96 (STAR Omniverse save fault; live WEB5 has the same code): unbuilt and unproven, checks paused by the Tech Lead. Merge Core#96 first.
- PR 799 (96437a9ffc): merged with Development then, checks paused; may need Development again.
- WEB6 `cosmo/entity-type-key` (ab5bffb2be): one-line tidy, no PR.
- Note for any session here: the Core submodule's fetch refspec is `main` only; fetch `+refs/heads/Development:refs/remotes/origin/Development` before branching.

## 27 December 2026: PR 852 and 799 CI results (Cosmo (Claude))

- PR 852: 69 checks passed including Core tests. Solution Integrity stays red until Core#96 merges; Qdrant failed starting a container (rerun); the coverage gate self-test is fixed on Development, now merged in (e28fb4145b).
- PR 799: the moved sandbox subscription tests needed their own replica set (port 27039) and the Swagger scan a running WEB4. CI now starts the former and leaves the latter to its script; Development merged (813ddd3282). CI pending.
- Open on Development: coverage fails because the public Blockscout explorer answers 403 to GitHub runners (`BlockscoutOASIS.UnitTests` live test); needs the public-chain owner.

## 28 December 2026: Solana tests and WEB6 catalogue (Cosmo (Claude))

- Solana tests no longer contact mainnet or devnet: the two CQL workflows, the fee acceptance test, the test harness and the unit test use a local test validator or a `.invalid` address (`cosmo/solana-local-validator`, da7b7753a0, for Development after PR 842). The v0 and v1 fee cases now submit their own transaction. Open: CI results (runs queued); v1 on validator 4.3.0 is unproven.
- WEB6 catalogue v15 (retired models and new prices) is on `cosmo/model-catalogue-v15`; usage protocol run 52327995306 passed. Open: merge after PR 842; going live needs David.
