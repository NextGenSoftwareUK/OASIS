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

## 2026-12-14 - No silent skips for retained-catalogue native tests - Cosmo (Claude)

Tech Lead asked for the Aptos `RetainedNativeCatalogueRunsSharedManagerThreeAndTwo` fix; the same `Assert.Inconclusive("Explicit retained ...")` guard existed at 36 sites in 36 test files (Aptos, Algorand, Ritual, Bitcoin, Cardano, Stellar, TON, Web3Core, XRPL, MinIO and others). Every site now fails with `Assert.Fail` when its opt-in is absent and carries `TestCategory("NativeEngineFixture")`, which the coverage workflow already excludes from default runs (`--filter "TestCategory!=NativeEngineFixture"`). Aptos project builds. Other projects were edited mechanically and not individually compiled (one-line `Assert.Inconclusive` to `Assert.Fail` swaps plus an attribute); CI compiles them.

## 2026-12-21 - Mongo conditional write failure now names its cause; legacy avatar revision analysis - Cosmo (Claude)

Bug from OPORTAL (My Avatar "A persisted profile revision is required"; Data popup "Mongo conditional native admission failed"). Done: `ExecuteConcreteConditionalOwnerAsync` now puts the failing phase and exception type into `OASISResult.Message` (and the text of an `ArgumentException`, OASIS's own validators only; driver/server errors stay type+code), instead of the generic sentence, with a unit test (null request -> "failed at validate-write: ArgumentNullException ... request"). Open: the avatar revision itself. `SelfAvatarProfileController.GetProfile` builds `AvatarProfileRevision(avatar.Version, avatar.VersionId)`, which throws for rows with `VersionId == Guid.Empty`. `AvatarManager.CreateProfileRequestContextAsync` (Core submodule) loads the rows with no stamping step, and `HolonManager-Private.Helpers` only assigns `VersionId` on a save. A correct fix needs a design call in Core (what the profile PATCH accepts as the expected revision of an unversioned legacy row, and how history/receipts treat the first stamped version: `HolonCommittedDelta`, `MongoNativeHolonHistory`), plus a Core-submodule commit; not a controller fallback. Any live-data migration waits for David's yes.

## 2026-12-21 - Legacy avatar revision: explicit unversioned state - Cosmo (Claude)

Built the Tech Lead's design. Core (OASIS-API-Core PR 44, branch cosmo/unversioned-profile-revision): `AvatarProfileRevision` accepts exactly (0, Guid.Empty) as the unversioned marker, adds `From`, `Matches`, `NextVersion`, `PreviousVersionIdForNextSave`, and still rejects other invalid pairs. Parent PR: Mongo, Neo4j and SQLite profile writers compare through `Matches` and stamp Version 1 with empty PreviousVersionId for an unversioned row; the WEB4 `GET /api/avatar/profile` returns the marker instead of throwing; doc `Docs/Devs/API Documentation/WEB4 OASIS API/Avatar-Profile-Revision.md`. Tests: Core unit tests 9/9 pass; SQLite integration test (real embedded engine, unversioned row edits once then conflicts, Version 1, PreviousVersionId empty) passes. Not run locally: Mongo and Neo4j engine tests (CI/Docker rule); their change is the same compare-and-next-version swap. Deviation from the brief: a row with Version 0 and a real VersionId stays a concrete revision (only empty VersionId or negative Version is unversioned). Known limit: a stored negative Version would still fail the Mongo history read before the patch; nothing was found with negative versions. No API surface changed in shape (REST route and JSON fields are the same, only the unversioned value is now returned); no gRPC/GraphQL/SDK method mentions it; Postman and MCP route catalogues need no change. No live data touched.
