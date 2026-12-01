# Recommendation 3: explicit consistency per route and provider (design, 1 December 2026)

Status: design, claimed on the claims branch ("CQL_COMPLETION_ROADMAP design recommendations 1-3"). Implementation follows in slices; the HyperDrive write-path slice is coordinated with the session that owns HyperDrive.

## The invariant

Every write result states how consistent it is, and a caller can choose to wait for replication without ever turning a committed write into a failure.

## Three consistency classes

| Class | Meaning | Where it comes from |
|---|---|---|
| `atomic` | The write is committed in one native transaction on the authoritative provider when the call returns. | Every storage provider's own save (the native transaction or conditional write). |
| `replicated` | Other providers on the route receive the write later through the durable outbox; each target obligation is observable by the write's `OperationId`. | Routed replication needs an outbox source plus a destination catalogue (`HolonReplicationRoutes.PlanAsync`): today MongoDB and SQLite. Other native outboxes (Neo4j, SQL Server, Oracle, DynamoDB, Google Cloud, Supabase, IPFS) accept only explicit bound enrollments; a SQL Server native run (CI 46606572838) confirmed routed planning is refused there. |
| `onChainFinal` | The write is final only after the chain confirms it (block inclusion plus the provider's confirmation depth). | Blockchain-category providers. |

A route's consistency is the class of its authoritative provider for the call's return, plus `replicated` for each target.

## Published per provider (extends recommendation 1)

`GET /api/data/query-cql/capabilities` gains `writeConsistency` per provider: `atomic`, plus `replicated` when the provider exposes an outbox source, or `onChainFinal` for chain providers. It is generated from source (`Scripts/cosmic_phase2b_capabilities_json.py`: a native `IHolonReplicationOutboxSource` in the provider project or a provider project it references), never declared by hand. Implemented for the phase 2b matrix providers on 1 December 2026; chain providers (`onChainFinal`) follow when they join the matrix.

## Caller choice: wait for replication

Save routes already carry `waitForAutoReplicationResult` (the legacy HyperDrive auto-replication flag, e.g. `AvatarManager.AuthenticateAsync` and the WEB4 save/delete routes). Reuse that one switch rather than adding a second: when it is true on an outbox-replicated route, plus an optional `replicationTimeoutMs` (0..30000, default 10000):

1. The authoritative save commits as today and its result is final.
2. The API then reads the outbox obligations for the write's `OperationId` until every target reports `Completed`, or the timeout ends.
3. The response adds `replication: { status: "complete" | "pending" | "reconciliationRequired", targets: [{ provider, outcome, attempts }] }`.
4. A timeout returns `pending` with HTTP 200. It never fails or retries the committed write, and it never bypasses the outbox (no direct writes to targets).

The read already exists: `IHolonReplicationOperationInventoryOutbox.ReadOperationObligationsAsync` (a paged, source-bound native read of one operation's obligations), implemented by the MongoDB, SQLite and Neo4j outboxes. No new outbox interface is added.

## Finding (1 December 2026)

`OASISRequest.WaitForAutoReplicationResult` is accepted by the WEB4 holon save and delete routes but is never applied: only `AvatarManager.AuthenticateAsync` reads it. Slice 3 therefore has to (a) return the write's `OperationId` from `HolonManager` through the HyperDrive conditional-write route (`OASISHyperDrive.RouteStorageOperationAsync`, which already holds it), (b) read that operation's obligations through the bound `IHolonReplicationOperationInventoryOutbox` of the authoritative provider, and (c) attach the status to the save/delete response, visible only to the writing actor. Until then the flag is documented as having no effect on holon routes.

## Slices

1. `writeConsistency` in the capability matrix (derived; unit-tested). Owner: COSMIC child session.
2. Implement the existing `IHolonReplicationOperationInventoryOutbox` on the remaining native outboxes, with native CI per provider. Done: MongoDB, SQLite, Neo4j (existing), SQL Server (CI 46610418891), Oracle (CI 46615891063), DynamoDB (CI 46625670163; a per-operation index item written in the delivery transaction, so the read is by key; writes made before it report notReplicated). Remaining: Google Cloud, Supabase, IPFS. These need native harnesses first: no CI runner sets the Supabase outbox fixture (`SupabaseSqliteHyperDriveTests` reads `OASIS_SUPABASE_ROUTING_DIRECTORY`, which no workflow provides), and Google Cloud (Firestore emulator) and IPFS (Kubo) outbox journeys have no workflow. Supabase additionally needs a new `oasis_read_outbound_operation` function in `supabase-outbound-schema.sql`, which the owner must apply to the hosted project.
3. The `replication` request/response block on WEB4 save endpoints, then every API surface (gRPC/GraphQL where they exist, npm SDKs, MCP tool, Postman, docs).
4. Hosted acceptance on Development once the three reference providers pass natively.

## Not in scope

Changing outbox delivery itself, distributed transactions across providers, or claiming read-your-writes across replicas (reads still report provenance through recommendation 6).
