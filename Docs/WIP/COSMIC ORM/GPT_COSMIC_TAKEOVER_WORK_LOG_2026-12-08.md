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
