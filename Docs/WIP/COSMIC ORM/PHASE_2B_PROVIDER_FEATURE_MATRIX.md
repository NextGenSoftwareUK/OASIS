# Phase 2b: provider × CQL feature matrix

Started 30 November 2026. Goal: every CQL query feature on every priority provider, translated natively by the
provider, or refused with an explicit `OASISResult` error. There is no client-side (in-memory) evaluation: the repo's
root-cause policy forbids fallback paths, so a feature a provider cannot express natively is refused, not emulated.

The 3 reference stores (MongoDB, SQLite, Neo4j) are tracked in `CQL_PARITY_CHECKLIST.md`. The generated
interface matrix is `PROVIDER_COSMIC_CAPABILITY_MATRIX.md`.

## What remains and why (1 December 2026)

Phase 2b covers every storage provider with a real local engine for CI. The rest fall into three groups:

- **Waiting on an owner schema step** (exact steps in `ACTIONS-FOR-DAVID.md`, entry COSMIC-PHASE2B-SCHEMA-2026-12-01): Supabase (generated jsonb column), Solr (description, isDeleted, sortable name), PocketBase (typed cql fields).
- **Refused by the store's design**: Redis, Meilisearch, Cassandra, ScyllaDB, Typesense, InfluxDB content, Firebase Realtime Database, Druid and Pinot (key-value backend), Weaviate (no NOT, unescapable wildcards, case-insensitive sort). Each keeps exact identity reads.
- **No local engine to prove against** (hosted-only services such as BigQuery, Snowflake, Redshift, Databricks, MotherDuck, Xata): identity reads until a hosted acceptance is authorised.

## Feature columns

1. Id equality / membership
2. Name/Description `==`
3. Name/Description `!=` (CLR complement: null and absent are unequal)
4. NOT, AND, OR
5. Contains
6. StartsWith / EndsWith (ordinal)
7. Text metadata `==`/`!=` and string operators
8. Whole-number metadata, all 6 comparisons (integral JSON numbers only)
9. True/false metadata `==`/`!=`
10. Ordering by Name/Description/Id (null first ascending, Id tie-break)
11. Paging in the store

✅ native and verified · 🚫 refused by design (reason below) · — not started

| Provider | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 | 10 | 11 | Done | Evidence |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| PostgreSQL | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | 11/11 | CI [46391346074](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46391346074) |
| SQL Server | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | 11/11 | CI [46391346056](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46391346056) |
| CouchDB | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | 🚫 | ✅ | 10/11 | CI [46412464888](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46412464888) |
| Azure Cosmos DB | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | 🚫 | ✅ | 🚫 | ✅ | 9/11 | CI emulator [46444034730](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46444034730) |
| Redis | ✅ | 🚫 | 🚫 | 🚫 | 🚫 | 🚫 | 🚫 | 🚫 | 🚫 | 🚫 | ✅ | 2/11 | identity reads only |
| Elasticsearch | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | 11/11 | CI [46430026081](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46430026081); metadata CI [51774035971](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/51774035971) |
| DuckDB | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | 11/11 | in-process native journey `DuckDbCqlBreadthNativeTests` 1/1 (16 checks) |
| ClickHouse | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | 11/11 | CI [46447974003](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46447974003) |
| TimescaleDB | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | 11/11 | CI [46456027635](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46456027635) |
| Neon | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | 11/11 | local Neon stack CI [46462538649](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46462538649) |
| PlanetScale (MySQL family) | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | 11/11 | MySQL 8.4 engine CI [46465747470](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46465747470); hosted Vitess not yet exercised |
| ArangoDB | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | 🚫 | ✅ | 10/11 | CI [46473417352](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46473417352) |
| Couchbase | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | 11/11 | CI [46479677976](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46479677976) |
| OpenSearch | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | 11/11 | CI [46486695023](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46486695023); metadata CI [51774041273](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/51774041273) |
| SurrealDB | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | 11/11 | CI [46493064753](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46493064753); metadata CI [51763208740](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/51763208740) |
| RavenDB | ✅ | ✅ | ✅ | ✅ | 🚫 | ✅ | ✅ | ✅ | ✅ | 🚫 | ✅ | 9/11 | CI [46504662196](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46504662196); metadata CI [51774033240](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/51774033240) |
| Cassandra | ✅ | 🚫 | 🚫 | 🚫 | 🚫 | 🚫 | 🚫 | 🚫 | 🚫 | 🚫 | ✅ | 2/11 | identity reads only |
| ScyllaDB | ✅ | 🚫 | 🚫 | 🚫 | 🚫 | 🚫 | 🚫 | 🚫 | 🚫 | 🚫 | ✅ | 2/11 | identity reads only |
| Typesense | ✅ | 🚫 | 🚫 | 🚫 | 🚫 | 🚫 | 🚫 | 🚫 | 🚫 | 🚫 | ✅ | 2/11 | identity reads only; probe CI [46512903549](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46512903549) |
| QuestDB | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | 🚫 | 🚫 | 🚫 | ✅ | ✅ | 8/11 | CI [46525941406](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46525941406) |
| Fly Managed Postgres | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | 11/11 | CI [46531041559](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46531041559) |
| Nile (local Nile engine) | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | 11/11 | CI [46536103387](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46536103387) |
| pgvector | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | 11/11 | CI [46536102835](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46536102835) |
| Oracle Database (Free 23ai) | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | 11/11 | CI [46539526709](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46539526709) |
| ArcadeDB | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | 11/11 | CI [46538329095](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46538329095); metadata CI [51770280763](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/51770280763) |
| PouchDB (CouchDB 3.5 server) | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | 🚫 | ✅ | 10/11 | CI [46548397914](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46548397914) |
| Litestream (local SQLite) | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | 11/11 | CI [46545939306](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46545939306) |
| DynamoDB (DynamoDB Local) | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | 🚫 | 🚫 | 9/11 | CI [46563196528](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46563196528); metadata CI [51762819163](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/51762819163) |
| Meilisearch | ✅ | 🚫 | 🚫 | 🚫 | 🚫 | 🚫 | 🚫 | 🚫 | 🚫 | 🚫 | ✅ | 2/11 | identity reads only |
| Milvus | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | 🚫 | ✅ | 10/11 | CI [51778343026](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/51778343026) (Milvus job) |
| Qdrant | ✅ | ✅ | ✅ | ✅ | 🚫 | 🚫 | ✅ | 🚫 | ✅ | 🚫 | ✅ | 7/11 | CI [51774044448](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/51774044448) |
| LanceDB | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | 🚫 | ✅ | 10/11 | CI [51797204837](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/51797204837) (LanceDB job) |
| Chroma | ✅ | ✅ | ✅ | ✅ | 🚫 | 🚫 | ✅ | 🚫 | ✅ | 🚫 | ✅ | 7/11 | CI [51807565966](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/51807565966) |

Total: 244/319 features native and verified (29 providers).

PostgreSQL-family CQL now opens connections through each provider's own `CreateConnection` profile (found by Nile); PostgreSQL 46536203266, TimescaleDB 46536210531, Fly 46536217181 and Neon 46536243911 re-verified on that fix.

## Why each refusal is by design

- **CouchDB ordering:** Mango sorts only through an index and silently drops documents that lack the sort field,
  so ordering by Name or Description would lose records. CouchDB pages natively in Id order.
- **CouchDB NOT:** Mango's `$not` around a field never matches documents where the field is null, absent or another
  type. NOT is therefore pushed down to the leaves with explicit complements (see `CouchDbCqlCompiler`).
- **Cosmos DB whole-number metadata:** exact numbers are stored in a framed string form (`_oasis_exact_numbers`), so a
  plain numeric comparison would be wrong.
- **Cosmos DB field ordering:** multi-field `ORDER BY` needs composite indexes that are not provisioned.
- **Redis:** a plain key-value store here, with no server-side query language (no RediSearch module).
- **Elasticsearch metadata:** filtered through a static nested `cqlMeta` mapping that keeps text, whole numbers and true/false apart.
  Name and Description are exact keyword fields written with every holon (`cqlContentVersion` 2, which adds typed `cqlMeta` entries); documents saved
  before them, or with text over 8191 characters, make content queries refuse (`CQL_CONTENT_INDEX_INCOMPLETE`)
  until re-saved, while identity reads still serve them.
- **ArangoDB ordering:** AQL `SORT` and string `<`/`>` use ICU collation, not byte order, so text ranges and Name/Description
  ordering are refused; ArangoDB orders and pages by identity.
- **Cassandra and ScyllaDB:** holon content is one `data_json` TEXT column, and their query language has no JSON
  functions or substring search in WHERE (`ALLOW FILTERING` only filters typed columns), so content cannot be native.
- **OpenSearch:** dynamic mappings already own `name`/`description` (text plus a 256-character keyword), so CQL writes
  dedicated `cqlName`/`cqlDescription` keyword fields with the same readiness gate and nested `cqlMeta` metadata as Elasticsearch.
- **Meilisearch:** filter equality is case-insensitive and type-loose (`rank = 20` also matches the string `"20"`), and
  there is no Contains or EndsWith. CQL's ordinal, typed semantics cannot be met.

## Open

- **Supabase:** holons are stored as `data_json` TEXT and queried through PostgREST, which filters only inside json/jsonb
  columns, returns every JSON scalar as text (`->>`), and orders by the database collation. Native content needs a
  generated jsonb column in the hosted schema; metadata and ordering would stay refused. Queued.
- **MySQL/MariaDB provider:** reuses `MySqlFamilyCqlCompiler` (authority-keyed); content is granted once its own native journey passes.
- **SurrealDB:** done with typed `cql_*` fields written beside the opaque `DataJson` on every save and a readiness gate;
  text, whole-number and true/false metadata filter from the typed `cql_meta` object written the same way.
- **RavenDB:** typed `Cql*` fields beside `DataJson`, `exact()` equality and prefix/suffix, non-stale waits and a readiness gate.
  Contains (analyzed search) and Name/Description ordering (lower-cased index terms) stay refused; typed metadata filters from `CqlMeta`.
- **Qdrant:** typed `cql_*` payload fields; Id, Name/Description and metadata `==`/`!=`, boolean composition and paging pass on the real engine ([51774044448](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/51774044448)). Contains, StartsWith/EndsWith, ordering and number ranges are refused (7/11).
- **Typesense:** a native probe (CI 46512903549) showed `name:=Apple` also matches `apple` (case-insensitive exact filter)
  and the auto schema coerced the string `"20"` into an int64 field, so `rank:=20` matches both. CQL's ordinal, typed semantics
  cannot be met; identity reads only.
- **Solr:** the provisioned canonical schema (`Scripts/TestHosts/Create-CosmicSolrEnvironment.py`) indexes `name` as an exact
  `string` field, but has no `description` or `isDeleted` field and no docValues on `name`. Without `isDeleted`, deleted rows
  cannot be excluded natively, so native paging would be wrong. Widening needs those schema fields added to the provisioned
  cores (owner-provisioned collections), then exact term/wildcard queries on `name`/`description`.
- **QuestDB:** holon content is one `data` column; `json_extract` can give exact Name/Description, ordering and paging natively
  (8/11; metadata refused because its JSON type cannot be checked). Verified in CI 46525941406 (tables provisioned WAL/DEDUP by the workflow).
- **ArcadeDB:** holons are one opaque `doc` string. Each save also writes typed `cqlName`/`cqlDescription`, null-first order keys and `cqlDeleted`/`cqlVersion`; records saved before that refuse content queries with `CQL_CONTENT_INDEX_INCOMPLETE` until re-saved. Typed metadata filters from the `cqlMeta` map written the same way.
- **Oracle:** strings compare in Oracle binary (UTF-8 byte) order through a "1"-prefixed key, so `""` stays distinct from NULL; typed metadata uses JSON_EXISTS path filters.
- **PouchDB:** reuses the CouchDB Mango compiler with camelCase top-level names (PouchDB's stored shape); field ordering refused as for CouchDB. CouchDB re-verified on that change (46550137879).
- **Firebase (Realtime Database):** REST queries allow one `orderBy` with one `equalTo`/range per request and no AND/OR, so content composition is refused by design (identity reads only).
- **DynamoDB:** every holon write path also writes typed `cql_name`/`cql_description` (plus code-point reversals so EndsWith runs as `begins_with`) and `cql_version`; content filters run natively as PartiQL over partition-key chunks of the catalogue. Items written before that refuse content queries with `CQL_CONTENT_INDEX_INCOMPLETE`. Text, whole-number and true/false metadata are written as typed attributes and filtered the same way; ordering and in-store paging are refused (no cross-partition order; Limit counts before the filter).
- **PocketBase:** holons are one opaque `data_json` text field its filters cannot inspect; typed collection fields are owner-provisioned. Queued; identity reads meanwhile.
- **Druid, Pinot:** stored through the shared key-value backend; content queries are out of scope by design (identity reads only).
- **EdgeSQLite:** a device sync-state store, not an OASIS holon storage provider; not applicable.
- **Weaviate:** probe CI 46567565575 (1.27.5): exact Equal and NotEqual (missing included) are correct, but there is no `Not` operator, `Like` wildcards cannot be escaped (literal `*`/`?` unmatchable), text sort is case-insensitive (not ordinal), filter values hit stopwords (`LessThan "a"` fails) and IsNull treats `""` as null. At most Id, ==, != and paging (4/11) after a schema migration; deferred as low value, identity reads meanwhile.
- **InfluxDB:** holon content is the `data_json` field of a time-series measurement; content would need the experimental Flux
  `json.parse` per row, so content queries stay refused by design (identity reads only).
- **CockroachDB:** PostgreSQL-wire but `COLLATE "C"` and jsonb behaviour need their own proof; identity reads only until then.
