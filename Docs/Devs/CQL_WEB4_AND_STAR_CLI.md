# Calling CQL: WEB4 API and STAR CLI

CQL v1 is a **bounded JSON query description**, not a text language. You post a JSON object to WEB4 and the server compiles
it for the chosen provider. The query can never contain executable C#, SQL or Cypher. This page covers how to call it; the
language itself (filters, operators, scalars, joins, grouping, federation, per-provider profiles) is in the CQL manual
(`Docs/WIP/COSMIC ORM/CQL_MANUAL.md`) and the runnable demos in `Examples/CosmicCqlDemo` (`README.md`).

## The endpoint

`POST {web4}/api/data/query-cql` (`CqlV1Controller`).

| Requirement | Detail |
|---|---|
| Auth | `Authorization: Bearer <JWT>` of a signed-in avatar. |
| `Idempotency-Key` | Required header. Use a new value for each new intent. Sending the same key again is refused with HTTP 409 (no replay). |
| Body | JSON object, at most 32,768 bytes. Unknown members are rejected. |
| Availability | The node needs a configured usage/storage admission route; a node without one refuses CQL. |

### Query kinds

Each kind has its own route and request shape.

| Route | Variant name in the CLI |
|---|---|
| `/api/data/query-cql` | `query` |
| `/api/data/query-cql/indexed` | `indexed` |
| `/api/data/query-cql/indexed/scalar` | `indexed-scalar` |
| `/api/data/query-cql/scalar` | `scalar` |
| `/api/data/query-cql/projection` | `projection` |
| `/api/data/query-cql/grouped` | `grouped` |
| `/api/data/query-cql/join` | `join` |
| `/api/data/query-cql/composition` | `composition` |
| `/api/data/query-cql/federation` | `federation` |

The request shapes are the `Cql*V1Request` classes in `ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI/Models/Data`. WEB4's
Swagger page shows each one with examples you can try.

### The basic query

```json
{
  "provider": "MongoDBOASIS",
  "filters": [
    { "field": "Name", "scalar": "String", "operator": "Contains", "value": "coffee" }
  ],
  "orderBy": "Name",
  "descending": false,
  "skip": 0,
  "take": 10,
  "includeMetadata": false
}
```

A filter names either one whitelisted canonical `field` or a typed `metadataPath` (up to four segments), a `scalar` type
(`String`, `Integer`, `Boolean`, `Guid`, `DateTime`, `UInt64`, `Decimal`, `Double`, `Single`), an `operator` (`Equal`,
`NotEqual`, `GreaterThan`, `GreaterThanOrEqual`, `LessThan`, `LessThanOrEqual`, `Contains`, `StartsWith`, `EndsWith`,
`Exists`, `IsNull`) and a `value`. `filters` are ANDed; `anyOf` is ORed. `anyChildren` and `anyDescendants` match holons by
their children.

### With curl

```bash
curl -X POST "https://api.web4.oasisomniverse.one/api/data/query-cql" \
  -H "Authorization: Bearer $OASIS_JWT" \
  -H "Idempotency-Key: $(uuidgen)" \
  -H "Content-Type: application/json" \
  -d @query.json
```

## SQL-like and free-text queries

WEB4 also accepts text. `Services/Cql/Text/cql-text.js` (parser) and `cql-ask.js` (drafting rules), embedded in the
WebAPI and run with Jint, are the single source of truth. Do not extend the browser copies in Web4Site.

| Route | Body | Result |
|---|---|---|
| `POST /api/data/query-cql/sql` (16 KB) | `{ "query": "SELECT * FROM MongoDBOASIS LIMIT 5", "parameters": {} }` | The typed endpoint's response. `X-OASIS-CQL-Path` names it. |
| `POST /api/data/query-cql/ask` (4 KB) | `{ "question": "...", "execute": true }` | As above plus `X-OASIS-CQL-Text` (URL-encoded SQL), or `{ sql }` when `execute` is false. |

With `"execute": false` both routes only compile and return `{ sql, path, body, scalarAlias }`. `ask` also takes
`provider` with `virtualMappingId` (the draft must use that saved mapping) or `publicExample: true`. The providers
catalogue (`GET /api/data/query-cql/providers`) gives each public row example its SQL-like form in `text`. The
WEB4 sandbox page uses these server routes. For reviewed public examples, WEB4 checks the draft against the selected provider and the published example keys before execution.

A focused federated ID lookup takes `pointLookupProviders` with two to eight distinct ready providers. Give the question one record GUID. The API checks that the draft preserves that exact ID and all selected sources. Use the focused scope by itself. Sandy (GPT)

Send rowSearchProviders with one to eight ready providers to draft a bounded row search on a field shared by the selected sources. On MongoDB, Neo4j and SQLite, Ask can search the Name field with an exact match or text containment. WEB4 rejects drafts that change the selected sources, use an unavailable field or exceed the result bound. Sandy (GPT)

`X-OASIS-CQL-Parse-Ms` is the server time spent compiling the text. The scripts are parsed once per process.

`X-OASIS-CQL-Scalar-Alias` carries the `AS` name of a scalar result. Errors: 400 `CQL_SQL_INVALID`, 422
`CQL_ASK_UNSUPPORTED`, 502 `CQL_ASK_DRAFT_FAILED`.

`ask` calls WEB6 `/v1/complete` with the caller's `Authorization` header. The base URL is the environment variable
`OASIS_WEB6_BASE_URL`; when unset, hosts starting `dev.` use `https://dev.api.web6.oasisomniverse.one` and all others
`https://api.web6.oasisomniverse.one`.

`CqlTextMiddleware` compiles before usage admission and gives the request the compiled query's path, so the existing
admission routes and tariffs apply and no new `PREPARED_STORAGE_ADMISSION_JSON` entries are needed.

On releases with native computed projections, ordinary stored MongoDB, SQLite and Neo4j row queries can select multiple CASE branches and nested COALESCE. Use LIKE for ordinal case-sensitive matching and ILIKE for ordinal ignore-case matching. Both support escaped wildcards. To name the comparison explicitly, use `Name COLLATE Ordinal LIKE 'ab%'` or `Name COLLATE OrdinalIgnoreCase NOT LIKE 'ab%'`. Named collations apply to string LIKE predicates.

### Query stored and virtual Holons together

In the WEB4 sandbox's virtual mapping flow, save a mapping that exposes a field named `rank` as Int32. Keep some records virtual and import a separate sample as full Holons with the same typed metadata field. Use the mapping ID shown by the sandbox in place of the example UUID, and select the provider that owns the mapping.

```sql
SELECT Id, CAST(metadata.rank AS INT32) AS Rank
FROM MongoDBOASIS WITH VIRTUAL MAPPING '6b0e8628-6791-41fd-806a-3aa152ff4d15'
ORDER BY Id LIMIT 10
```

Compare the returned IDs against your full import and virtual sample. The SQL endpoint routes the request to the mixed projection. To count present rank values, use the same mapping with this query.

```sql
SELECT COUNT(CAST(metadata.rank AS INT32)) AS Ranked
FROM MongoDBOASIS WITH VIRTUAL MAPPING '6b0e8628-6791-41fd-806a-3aa152ff4d15'
```

In Ask Your Data, select the same provider and saved mapping. Ask “Count the stored and virtual records with a present integer rank and call the result Ranked.” For API clients, send the question with `provider`, `virtualMappingId` and `execute: false` to review the drafted SQL and its compiled request before deciding whether to execute it.

### Aggregate computed mapped values

On releases with mixed computed aggregates, keep the saved mapping ID and use known field types for both the stored and virtual records. These examples use a text field named `region` and the Int32 `rank` field from the preceding example.

```sql
SELECT MIN(COALESCE(CAST(metadata.region AS STRING), 'unknown')) AS FirstRegion
FROM MongoDBOASIS WITH VIRTUAL MAPPING '6b0e8628-6791-41fd-806a-3aa152ff4d15'
```

```sql
SELECT AVG(COALESCE(CAST(metadata.rank AS INT32), 0)) AS MeanRank
FROM MongoDBOASIS WITH VIRTUAL MAPPING '6b0e8628-6791-41fd-806a-3aa152ff4d15'
```

`MIN` and `MAX` accept text COALESCE or a Boolean CASE with literal text branches. `SUM` and `AVG` accept Int32 COALESCE. The reducer uses one winning row per logical identity. In the average example, missing ranks contribute zero and the result uses the decimal domain.

For Ask Your Data, select the same provider and mapping. Ask “Average the integer rank across stored and virtual records, treating missing ranks as zero.” Review the drafted SQL before running it.

## From the STAR CLI

Beam in first (`avatar beamin <username> <password>`); `cql` runs as that avatar with its JWT.

```
cql variants                                  # list the query kinds
cql example                                   # print a starter query
cql run query --file query.json               # run a query from a file
cql run query --json '{"provider":"MongoDBOASIS","take":5}'
cql run grouped --file grouped.json --web4 https://dev.api.web4.oasisomniverse.one
cql run query --file query.json --idempotency-key my-intent-1
```

- `--web4` (or the `OASIS_WEB4_URL` environment variable) picks the WEB4 node. It must be `https`, or loopback `http`.
- A fresh `Idempotency-Key` is generated for every run unless you pass `--idempotency-key`. Re-running a query therefore
  works; re-sending a fixed key returns the endpoint's 409.
- Use `cql run projection --file projection.json` with an ordinary stored-row computed-column request. Use `cql run query --file query.json` with a Like filter and the optional `value.comparison` for explicit matching.
- The CLI checks only that the query is a JSON object within the 32 KiB limit. The server validates everything else and its
  error is shown as returned, with the HTTP status.
- With `--json` the response is machine-readable: `{ "success": true, "message": ..., "data": <server response> }`.

Implementation: `STAR ODK/NextGenSoftware.OASIS.STAR.CLI.Lib/StarCqlCommand.cs` (parsing and request, unit-tested) and
`STAR ODK/NextGenSoftware.OASIS.STAR.CLI/Program.CqlCommands.cs` (wiring).

## From C# (SDK)

Post the same JSON with any `HttpClient`, as in `Examples/CosmicCqlDemo`. `StarCqlCommand.ExecuteAsync` is a small worked
example of the headers and body the endpoint expects.

## Related

- Native import (holonizing existing provider data): `NATIVE_DATA_IMPORT.md`.
- STAR CLI command reference: `STAR_CLI_Implemented_Commands.md`.

The [provider-by-provider browser evidence](../WIP/COSMIC%20ORM/GPT_SANDBOX_TRACK_9_ROUTING_COVERAGE.md) links exact probes for the separate routing, typed CQL, SQL and WEB6 Ask paths. Sandy (GPT)
