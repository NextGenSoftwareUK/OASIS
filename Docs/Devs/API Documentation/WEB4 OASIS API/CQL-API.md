# CQL API

CQL v1 is a bounded JSON query description, not a text language: the server compiles it for the chosen provider, so a query can
never contain executable C#, SQL or Cypher. Route: `api/data/query-cql`. The full guide (request shapes, curl, the STAR CLI `cql`
command) is [CQL_WEB4_AND_STAR_CLI.md](../../CQL_WEB4_AND_STAR_CLI.md); the language is in the CQL manual
(`Docs/WIP/COSMIC ORM/CQL_MANUAL.md`). Postman:
[WEB4-NativeData-Sandbox-CQL.postman_collection.json](WEB4-NativeData-Sandbox-CQL.postman_collection.json).

## Requirements

- `Authorization: Bearer <JWT>`.
- `Idempotency-Key: <new value per intent>`. Reusing a key is refused with HTTP 409.
- Body is a JSON object of at most 32,768 bytes; unknown members are rejected.
- The node needs a configured usage/storage admission route; a node without one refuses CQL.

## Endpoints

| Method | Route | Does |
|---|---|---|
| GET | `/api/data/query-cql/providers?examplesVersion=2` | Enrolled readiness and checked Rows/Federation examples; version1 defaults to leaf-only |
| GET | `/api/data/query-cql/capabilities` | Certified provider x feature matrix: each of 11 CQL features `native` (verified in CI) or `refused` (CQL error, never evaluated in memory), the derived `cqlTier` (gold/silver/bronze), `writeConsistency` (`atomic`, plus `replicated` when the provider has a native outbox), CI evidence runs, and this node's live hosted availability |
| POST | `/api/data/query-cql/demo-identities` | Authenticated owner-scoped sample IDs for1–2 native keys; no provider I/O or access grant |
| POST | `/api/data/query-cql` | Filtered, ordered, paged query |
| POST | `/api/data/query-cql/indexed` | Query against an indexed alias |
| POST | `/api/data/query-cql/indexed/scalar` | Scalar over an indexed alias |
| POST | `/api/data/query-cql/scalar` | Count, sum and other scalars |
| POST | `/api/data/query-cql/projection` | Selected columns |
| POST | `/api/data/query-cql/grouped` | Grouping and aggregates |
| POST | `/api/data/query-cql/join` | Bounded join of two sources |
| POST | `/api/data/query-cql/composition` | Staged composition over a projection |
| POST | `/api/data/query-cql/federation` | One query across several providers |
| POST | `/api/data/query-cql/sql` | Compile and optionally run a SQL-like statement |
| POST | `/api/data/query-cql/ask` | Draft CQL through WEB6 and optionally run it through the typed WEB4 endpoint |

For Ask, send `question` and set `execute` to `false` to review the draft. Set `publicExample` to `true` with the selected `provider` to require the draft to preserve a reviewed public row example, including its keys and timeout. WEB4 rejects a different source, filter, or out-of-bounds page with HTTP 422 before executing a query. A public example and a saved virtual mapping are mutually exclusive.

For a focused federated ID lookup, send `pointLookupProviders` with two to eight distinct ready providers and put one D-format record GUID in `question`. Pick providers that expose the same GUID identity contract. Choose this scope on its own. WEB4 verifies the exact ID, named providers and result bound in the generated query before it can run. Sandy (GPT)

On WEB4 releases with named row-search Ask, send `rowSearchProviders` with one to eight distinct ready providers. The providers must share searchable fields. Send this scope without `provider`, `pointLookupProviders`, `publicExample`, or `virtualMappingId`. A mixed or invalid scope returns HTTP 400. A provider set with no supported shared field or a draft outside the selected scope returns HTTP 422. Sandy (GPT)

On releases with mixed computed aggregates, SQL for a saved virtual mapping supports ungrouped `MIN` and `MAX` over text COALESCE or a Boolean CASE with literal text branches. It also supports `SUM` and `AVG` over Int32 COALESCE. The existing mixed projection endpoint reduces the winning stored or virtual value once per logical identity and returns one scalar. The coalesced replacement participates in the reduction and an integer average uses the decimal domain. Ask can draft these shapes using known mapped field types and the supplied mapping ID.

Grouped mixed queries can reduce an already projected computed value after the stored and virtual records
have been reconciled by logical identity. In mixed request JSON, set the grouped column's
`projectedInputAlias` to the exact alias of a computed entry in `columns` and omit `selection` for that
aggregate. Use text COALESCE and Boolean CASE with literal text branches for `LongCount` (including
`distinct`), `Min`, and `Max`. Int32 COALESCE also supports `Sum` and `Average`. Reuse the same
projected alias across reductions when the input and operands match. Direct provider grouping requires
its existing direct selection contract.

```sql
SELECT CAST(metadata.team AS STRING) AS Team,
       SUM(COALESCE(CAST(metadata.amount AS INT32), 0)) AS Total
FROM MongoDBOASIS WITH VIRTUAL MAPPING '<saved-mapping-id>'
GROUP BY Team
HAVING Total >= 10
ORDER BY Total DESC
LIMIT 5
```

### Example

```http
POST /api/data/query-cql
Authorization: Bearer YOUR_TOKEN
Idempotency-Key: 6f1f0c1e-3a55-4a0e-9b8f-2f9c1d7b9a10
Content-Type: application/json

{
  "provider": "MongoDBOASIS",
  "filters": [ { "field": "Name", "scalar": "String", "operator": "Contains", "value": "coffee" } ],
  "orderBy": "Name",
  "take": 10
}
```

### Computed columns on native stored rows

MongoDB, SQLite and Neo4j support multiple CASE branches and nested COALESCE in ordinary stored-row projections. Branches and operands use matching exact scalar types. Use a typed NULL, such as `CAST(NULL AS STRING)`, when a CASE branch can return null.

```sql
SELECT CASE WHEN Version >= 2 THEN COALESCE(Description, Name)
            WHEN Version = 1 THEN Name ELSE 'Old' END AS Label
FROM MongoDBOASIS LIMIT 5
```

The typed projection route accepts a column with `alias` and `expression`. The tree is limited to 63 nodes and eight levels. General computed expressions apply to ordinary row projections.

- `Case` takes `condition`, `whenTrue` and `whenFalse`. Its condition uses the typed WHERE tree and supports scalar predicates.
- `Coalesce` takes `left` and `right`.
- `Path` takes a canonical `field` or a `metadataPath` with its exact `valueType`.
- `Literal` takes its exact `valueType` and `value`.

### Ordinal LIKE on native stored rows

Use `ILIKE` or `NOT ILIKE` for explicit ordinal ignore-case matching. Typed requests use the same Like and NotLike operators with `comparison: "OrdinalIgnoreCase"` inside the value. Accent differences and different Unicode normalization forms still compare as distinct. Wildcards, escapes and null handling follow LIKE. In SQL text, `COLLATE Ordinal` and `COLLATE OrdinalIgnoreCase` can precede LIKE or NOT LIKE on a string field.

MongoDB, SQLite and Neo4j row queries support LIKE and NOT LIKE on admitted string fields. A percent sign matches zero or more Unicode scalar values. An unescaped underscore matches one scalar value. Use ESCAPE to match a literal percent sign, underscore, or escape character. Matching is ordinal and case-sensitive. NOT LIKE excludes null and missing values.

The SQL request can use a named pattern parameter with execute:false to review the compiled request. The corresponding typed filter is:

```json
{ "field": "Name", "scalar": "String", "operator": "Like", "value": { "pattern": "Book_%!%", "escape": "!" } }
```

The typed filter accepts an optional escape string and a pattern of at most 512 UTF-16 code units. Selected-result and grouped filters retain their existing pattern subset. General patterns require a native stored-row provider. Virtual mapping filters have their own feature set.

The bounded SQL-like named federation can include an admitted SQLServerDBOASIS source with the same Id GUID predicate as the other named providers. Use one equality or an IN list on Id, omit ORDER BY and aggregation, and stay within the advertised bounds. The original owner’s browser returned four exact copies across MongoDB, Neo4j, SQLite and SQL Server while an independent visitor returned zero private rows. Sandy (GPT) [Owned browser CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49197389615)

Polygon and Arbitrum use the active profile’s key. For the reviewed finalized-header source the native key is the logical Id GUID. An account profile uses its advertised account-address metadata field. Sandy (GPT) [Owned header browser CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49198727782)

## OCHAIN proofs

Set `includeProofs` to `true` in `POST /api/data/query-cql`, in a named federation source, or beside `query` or `question` in the `/sql` and `/ask` requests. Each row then carries `oChain`: `status` (`Intact`, `Mismatch` or `NoStamp`) and, when it is `Intact`, a `proof` of that version. The check reads nothing more from the database. `Intact` means that the row matches its own stamp. It does not show that the row is the newest version or that its history was not made again; for that, use the verify call with a value you kept. While OCHAIN is off, a query with `includeProofs` answers 409 with `OCHAIN_OFF` and is not run.

Only queries that return whole holons can carry proofs, such as `SELECT * FROM MongoDBOASIS`. Selected columns, totals and joins return `CQL_PROOFS_UNSUPPORTED`, and indexed sources refuse the option. For a proof up to a subtree root use the [OCHAIN API](OChain-API.md).

## STAR CLI

`star cql variants`, `star cql example`, `star cql run <variant> --file query.json [--web4 <url>] [--idempotency-key <key>]`.

---

**← Back to the [WEB4 API index](README.md)**

## Existing private holons in the WEB4 browser

In the [WEB4 sandbox](https://web4.oasisomniverse.one/web4-sandbox.html), open **Failover & Replication** and choose **Use an existing private holon**. The signed-in original owner supplies the source provider and holon ID. The browser checks the owner and privacy of the returned record before enabling the saved-copy routing controls. The owned Urbit browser scenario verified all three replicas, failover and balanced reads, and denied an independent visitor the private source and routed copies. Sandy (GPT) [Owned CI 49203491637](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49203491637)

The [provider-by-provider browser evidence](../../../WIP/COSMIC%20ORM/GPT_SANDBOX_TRACK_9_ROUTING_COVERAGE.md) links each verified routing, typed CQL, SQL editor and real WEB6 Ask scenario. Sandy (GPT)

## Prepare a private snapshot from a virtual row

Use `POST /api/native-data/virtual-mappings/snapshot/prepare` with the authenticated mapping owner. Supply `provider`, `mappingId`, `rowId` and a bounded `query` matching the virtual result. The response contains the prepared private holon. Save it through `POST /api/data/save-holon` with a stable operation ID and `expectedRevisions[holon.id] = null`. The provider-specific snapshot route continues to use the same ownership and result checks.

The generated gRPC action is `RestNativeDataService.PrepareVirtualSnapshotById`, GraphQL mutation is `nativeDataPrepareVirtualSnapshotById`, and the JavaScript method is `oasis.nativeData.prepareVirtualSnapshotById({ provider, mappingId, rowId, query })`. MCP can call the exact route through `web4_api_call`. Sandy (GPT)
