# Subscription ledger on holons

Every former Mongo collection of the subscription accounting is now one **ledger kind**: each record is an ordinary holon saved through
the Core COSMIC session (native transaction, per-holon revision checks, unique keys, replication), owned by the OASIS system account,
in the environment's one database. No raw collection, `MongoClient` or index exists in this code.

Built on `OurWorldHolonStore` (`Services/OurWorld`): the same manager/provider acquisition, conflict exception and `kind` metadata key.

## Files

| File | Purpose |
|---|---|
| `LedgerKind<T>` / `ILedgerKind` / `LedgerFields` | Describes one document type: former collection name, natural key, scalar query projections, alternate unique keys. Declare once as `static readonly`. |
| `LedgerKinds*.cs` | The kinds (`LedgerKinds.UsageEvents`, ...). Add yours as `partial class LedgerKinds` in your own file. |
| `LedgerKeys*.cs` | Compile-time constants for projected field keys (`LedgerKeys.UserId` = `"ledger_UserId"`). Add yours as `partial class LedgerKeys`. |
| `LedgerStore` | Acquires the host store; `RunAsync(callback, ct, onRetry)` = one retried unit of work. |
| `LedgerSession` | One attempt of a unit of work (replaces `IClientSessionHandle`). |
| `LedgerDocument` | Schemaless record (replaces free-form `BsonDocument` rows). |
| `LedgerKinds.Billing.cs` / `LedgerKeys.Billing.cs` | The billing, grant, app-account, overage, notification and reconciliation kinds and their projected keys (see below). |
| `LedgerRecords.cs` | Small record classes: `UsageReceiptRecord`, `UsageMigrationRecord`. |
| `LedgerKinds.Security.cs` / `LedgerKeys.Security.cs` | The security-state kinds (MFA, access log, version purge, sealed-history switches) and their projected keys (see below). |

## Model

* **Identity**: holon id = first 16 bytes of SHA-256(`"<kind name>:<natural key>"`). Create-only therefore means "unique key"; two replicas inserting the same key conflict at commit.
* **Document**: the full record is one `System.Text.Json` string (`ledger_document`), so decimals are exact. The document is the source of truth.
* **Projections**: only fields you filter or order by are also written as scalar metadata (`ledger_<Field>`): strings, longs, bools; times are UTC **ticks** (`long`); lists are one delimited string `"|a|b|"` (membership = `Contains("|a|")` in memory or a string match).
* **Unique keys**: each former *non-primary* unique index becomes a `LedgerUniqueKey<T>(scope, selector)` on the kind (null selector result = no claim). Declared per session on first use of the kind.
* **Storage per save (keep it small)**: the document is stored once (`ledger_document`) and a projection exists only if some query filters or orders by it (check with a search for the `LedgerKeys` constant before adding one; a kind that is only read by key, such as `UsageReceipts`, projects nothing). Every ledger record also carries `oasis_revision_history = current-only`, so the Mongo provider keeps no archive of earlier saves inside the record (a counter or subscription record is rewritten on every request: an archive would grow with each one and a hot record would reach the 16 MB document limit). A record written before the marker existed gets it on its next save, and an archive it already has is kept unchanged, never deleted. Other stores of the unit of work (the `CosmicWriteReceipt` acknowledgement with the full record, the lineage, operation and migration fences) are Core/provider evidence and stay as they are; see the 2026-12-23 storage entry in `Docs/WIP/Release and Status/THREE_DATABASES_WORK_LOG.md`.
* **Transactions**: `LedgerStore.RunAsync` runs the callback on a fresh `LedgerSession` per attempt, commits (one native transaction), and on a lost race (`COSMIC_CONCURRENCY_CONFLICT`, concurrent write, `COSMIC_UNIQUE_KEY_CONFLICT`, create-only identity already held) re-runs the **whole callback** after a jittered back-off, 12 attempts, then throws `SubscriptionUsageConflictException`. So callbacks must re-read everything they decide on and must not keep state between attempts. Domain exceptions (`SubscriptionUsageLimitException`, ...) pass straight through and nothing is committed.
* **Fences**: a write that only exists to serialize (e.g. `AuthorizationVersion + 1` on the subscription) is a normal `Replace`; the revision check does the serializing.
* **Reads**: `GetAsync` returns one canonical instance per record per attempt, so it sees this attempt's own `Insert`/`Replace` (and returns `null` for something deleted in it). `FindAsync`/`AnyAsync`/`CountAsync` read **committed** data only and do not see this attempt's pending writes; if a flow needs both (e.g. history including rows it just inserted), track them locally (see `ImportOpeningBalanceAsync`).
* **Nothing is written magically**: only documents passed to `Insert`, `Replace` or `Delete` are written, exactly like the Mongo operations they replace. `Replace`/`Delete` need a document read in this attempt with tracking (`GetAsync`, `GetOrCreateAsync`, tracked `FindAsync`); otherwise they throw.
* **Legacy v1 collections** (aggregates, un-fingerprinted operations, legacy archive) are treated as empty. The opening-balance marker holon (`UsageMigrations`, id `v1-opening-balance`) and the empty-new-installation setting keep their meaning.

## LedgerSession API

```csharp
Task<T>       GetAsync<T>(LedgerKind<T> kind, string key, CancellationToken ct = default)            // tracked, null if absent
Task<T>       GetOrCreateAsync<T>(kind, key, Func<T> create, ct)                                       // missing => Insert(create())
Task<List<T>> FindAsync<T>(kind, Expression<Func<Holon,bool>> filter = null,
                           Func<IQueryable<Holon>,IQueryable<Holon>> shape = null,                     // ordering / Skip / Take
                           int maximum = 10000, bool track = true, CancellationToken token = default)
Task<T>       FirstOrDefaultAsync<T>(kind, filter, shape, track, token)
Task<bool>    AnyAsync(ILedgerKind kind, filter, ct)
Task<int>     CountAsync(ILedgerKind kind, filter, ct)
IAsyncEnumerable<T> StreamAsync<T>(kind, filter, Func<IQueryable<Holon>,IOrderedQueryable<Holon>> order, int pageSize = 500, ct)  // untracked pages; order MUST be total
T             Insert<T>(kind, T value)      // create-only; returns value, now tracked
Task<T>       PutAsync<T>(kind, T value, ct) // upsert of a freshly built document (was ReplaceOne IsUpsert): replace if the key exists (revision-checked), else insert
void          Replace<T>(kind, T value)     // revision-checked; value must have been read (or inserted) in this attempt
void          Delete<T>(kind, T value)      // permanent, releases unique keys; value must have been read in this attempt
bool          HasChanges
```

Filters are CQL expressions over the holon row; always use `CosmicQueryMetadata.Value<T>(row, LedgerKeys.X)` with constants:

```csharp
await session.FindAsync(LedgerKinds.UsageAudit,
    row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.UserId) == userId
        && CosmicQueryMetadata.Value<long>(row, LedgerKeys.OccurredAtUtc) >= startTicks,   // LedgerFields.Ticks(DateTime)
    q => q.OrderByDescending(row => CosmicQueryMetadata.Value<long>(row, LedgerKeys.OccurredAtUtc)).Take(50));
```

`$group` / `$sum` / `$lookup` / `$facet` become: `StreamAsync` (or paged `FindAsync` with `Skip`/`Take`) and fold in memory with `decimal` (exact). A `$lookup` is a second keyed `GetAsync`/`FindAsync` (membership of many ids: filter `ids.Contains(...)` on a projected field, or `GetAsync` per id).

## How to port a partial

| Mongo code | Holon code |
|---|---|
| `IClientSessionHandle session` parameter | `LedgerSession session` |
| `TransactAsync((session, ct) => ...)` | unchanged (same name, now `LedgerSession`); read-only paths without a commit use `ReadAsync(...)` |
| `coll.Find(session, x => x.Key == v).FirstOrDefaultAsync(ct)` (key = the kind's key) | `await session.GetAsync(LedgerKinds.X, v, ct)` |
| `coll.Find(session, x => x.A == a && x.B == b).ToListAsync(ct)` | `await session.FindAsync(LedgerKinds.X, row => Value<string>(row, LedgerKeys.A) == a && ..., token: ct)` (project A, B in the kind) |
| `.Sort(...).Limit(n)` | `shape: q => q.OrderBy...(...).Take(n)` |
| `Find(...).AnyAsync` / `CountDocumentsAsync` | `AnyAsync(kind, filter)` / `CountAsync(kind, filter)` |
| `coll.InsertOneAsync(session, doc)` | `session.Insert(LedgerKinds.X, doc)` |
| `coll.ReplaceOneAsync(session, filter, doc)` | `session.Replace(LedgerKinds.X, doc)` after reading `doc` with `GetAsync`/tracked `FindAsync` |
| `ReplaceOne(..., IsUpsert = true)` with a freshly built document | `await session.PutAsync(kind, value, ct)` |
| `ReplaceOne(..., IsUpsert = true)` that edits the existing one | `var e = await GetAsync(...); var v = e ?? new ...; ...; if (e == null) Insert else Replace` |
| `UpdateOneAsync(filter, $set/$inc ...)` | read the document, change it, `Replace` (the revision check makes `$inc` safe) |
| `UpdateOne(filter with conditions)` + `ModifiedCount == 0` | read, check the same conditions in code, throw the same exception, else `Replace` |
| `DeleteOneAsync` | `session.Delete(kind, doc)` |
| `BsonDocument` rows | `LedgerDocument` (`Create`, `Set`, `Text`, `Money`, `Time`, `Get<T>`) in a `LedgerKind<LedgerDocument>` |
| `Aggregate` with `$group`/`$sum` | `StreamAsync` + in-memory fold with `decimal` |
| unique index | the kind's key (primary) or a `LedgerUniqueKey<T>` (other) |
| non-unique index | a projected field in the kind (`LedgerFields.Text/Number/Time/...`) |
| `_database.DatabaseNamespace.DatabaseName` | `_scope` |
| `[BsonId]`, `[BsonRepresentation]`, `[BsonIgnore*]` | remove; `[JsonIgnore]` for computed/derived properties |
| retry-on-duplicate-key handling | remove: `RunAsync` already re-runs the callback on a lost race |

Kinds already defined:

* `LedgerKinds.cs`: `UsageEvents`, `UsageBuckets`, `UsageAudit`, `UsageReceipts`, `UsageMigrations`, `Subscriptions`, `Orders`, `BillingAudit`.
* `LedgerKinds.Billing.cs`: `AppAccounts` (key AppId), `OverageStatements` (Id; unique key `stripe_invoice`), `OverageAdjustments` (Id), `Grants` (GrantId), `GrantBuckets` (Id = grantId:month), `NotificationSettings` (`LedgerDocument`, Id), and the reconciliation kinds `UsageExternalReceipts` (Id = source:[service:provider:]externalId; immutable provider/Stripe evidence) and `ReconciliationReports` (Id = hash of the derived state without the check time, so identical states share one report and only `CheckedAtUtc` moves forward, via `GetAsync` + `Replace`).
Add every other kind to `LedgerKinds.<Area>.cs`, its field keys to `LedgerKeys.<Area>.cs`, and (if it must be empty before an empty-new-installation ledger is initialised) to `LedgerKinds.ProtectedFromEmptyInitialization`.

## What one billed request writes (authorize, start, settle)

The usage protocol is a real two-step flow: a caller authorizes (a reservation), records a durable claim of its own (the service outbox), marks the reservation executing (start), does the provider work (up to the 15-minute lease), and settles later, inline or from the settlement worker with retries. Settle cannot join authorize in one transaction because its input (the measured outcome) does not exist until the work is done. Start cannot join authorize either: the caller's own outbox claim sits between them on purpose (WEB4 must never show "executing" for work the caller has no durable record of, because an executing reservation that lapses is held as `recovery-required` and never released until provider evidence exists). So there are three units of work per request, each kept as small as its invariants allow:

| Phase | Holons written | Audit row | Reads |
|---|---|---|---|
| authorize | subscription (the `AuthorizationVersion` fence), operation (insert), the month bucket (its day counter moves in the same write; the pool's shard bucket too for a pooled app) | `authorized`: balance deltas only, no copy of the operation | opening-balance marker (once per repository), operation (idempotency), subscription, the month bucket; ownership of every saved record in one batched read (below) |
| start | the operation (status `executing`, `ExecutionStartedAtUtc`) | none: it moves no balance | operation |
| settle | operation, the month bucket (and its day counter), one receipt claim per provider receipt | `settled`: the settlement request and its deltas | operation, both buckets, receipt claims |

Why these rows exist: the reconciler proves each bucket equals the sum of immutable audit deltas, so every balance movement keeps one audit row (`authorized`, `settled`, `expired`, `recovery-required`, `correction`, grants, opening balances). A state change that moves no balance (start) does not. The opening-balance marker is written once and never changed, so a repository remembers a committed read of it and later units of work skip the read (a missing marker is refused every time; only a committed one is remembered). Entries written before this change keep their `executing` rows and `authorized` payload copies; nothing reads them.

### Usage buckets: one month holon per subject

A subject's (an avatar's or a pooled app shard's) usage of one UTC month is ONE holon, id `subject:month:yyyy-MM` (`SubscriptionUsageBucket`, kind `UsageBuckets`). It holds the month counters and `Days`, a sorted map `yyyy-MM-dd` to `SubscriptionUsageDay` of at most 31 entries (only days with activity; a zero counter is not serialized). Authorize and settle read and replace that one holon (revision-checked), so a billed request writes one bucket instead of two. Readers that need the former month and day buckets (reconciler, pool aggregates, app request charge check, daily series) call `UsageBucketViews.Expand`, which yields the month and one logical `subject:day:yyyy-MM-dd` bucket per entry; the reconciler therefore still proves every logical bucket equals the sum of its audit deltas. The logical day bucket is never stored. The holon ledger has not been released (Development and master have no `Services/Subscription/Ledger`), so there is a single layout and no older readers; the only importer of opening balances (`ImportOpeningBalanceAsync`) goes through the same `ApplyDeltaAsync`.

### Batched ownership read (Core)

Every holon a unit of work saves is checked against its stored owner before the write. On a held native transaction that was one point read per record. A provider whose held transaction implements `ICosmicNativeTransactionBatchAuthorityCommands` (MongoDB does) answers the whole unit with one `$in` find (up to 64 records, same observation, row and byte bounds, an incomplete or foreign result faults the transaction); other providers keep one point read per record. Tests: `CosmicNativeAuthorityBatchTests` (Core.UnitTests, 14).

## Tests

Real tests run on the disposable replica set CI provides (`SUBSCRIPTION_TEST_MONGODB_URI=mongodb://127.0.0.1:27029/?replicaSet=oasisRecoveryRs`) through `OurWorldNativeFixture` (a real MongoDB provider and HyperDrive V2 manager; the fixture drops its throwaway database). See `BootstrapAuthorityNativeTests`.

## Security-state kinds (MFA, access log, version purge, sealed history)

The four former raw-collection stores keep their class names (`MongoMfaStore`, `MongoAccessLogStore`, `MongoHolonPurgeStore`, `MongoHolonSealStore`) and interfaces; each now takes a `LedgerStore` and holds no database, collection or index. Kinds in `LedgerKinds.Security.cs`:

| Kind (former collection) | Key | Projected fields | Notes |
|---|---|---|---|
| `AvatarMfa` | AvatarId | none | Upsert through `PutAsync`. |
| `AvatarMfaChallenges` | Id (SHA-256 of the token) | `ExpiresAtUtc` | Attempt count and single-use consume are read, decide, revision-checked write: of two racing callers one loses, re-reads and gets `false`/the next count. |
| `AvatarMfaEvents` | Id | `Id`, `AvatarId`, `OccurredAtUtc` | Newest first per avatar. |
| `AccessLogEvents` | Id | `Id`, `AvatarId`, `OccurredAtUtc`, `HolonIds` (delimited list) | A batch is one native transaction. |
| `HolonPurge` | HolonId | `Id`, `Status`, `PurgeAfterUtc` | The worker lists due entries on (`Status`, `PurgeAfterUtc`); hold, schedule and purged each re-read the entry, so none overwrites another. |
| `HolonPurgeAudit` | Id | none | Insert-only. |
| `AvatarVersionPurge` | AvatarId | `Id` | An empty choice deletes the record. |
| `AvatarHolonSeal` | AvatarId | `Id`, `Enabled` | No record = off. |

**Retention without TTL indexes.** Holons have no TTL, so what the TTL indexes did is a bounded purge pass run by a hosted worker:

* Access log: `AccessLogService.PurgeExpiredAsync` (called by `AccessLogFlushHostedService` every 10 minutes) deletes events older than `AccessLog.RetentionDays` in batches of 500, at most 10 batches per cycle. Off while logging is disabled or `RetentionDays` is 0.
* MFA: `MfaRetentionHostedService` (every 5 minutes) deletes challenges past `ExpiresAt` and events older than `Security.Mfa.EventRetentionDays` (0 keeps events forever), batches of 500, at most 10 per cycle. Inert while `Security.Mfa.Enabled` is false.

Tests: `SecurityStateHolonNativeTests` and `AccessLogDrainNativeTests` (replica set; they run in `.github/workflows/our-world-holons-native.yml`).
