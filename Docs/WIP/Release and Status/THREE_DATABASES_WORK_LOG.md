# Three databases work log

Rule (David, 14 Dec 2026, AGENTS.md "Only three databases"): one Mongo database per environment, named only by `MongoDBOASIS.DBName` (`OASISAPI_DEV`, `OASISAPI_STAGING`, `OASISAPI_LIVE`; the public sandbox keeps `OASISAPI_SANDBOX`).

## 2026-12-14 - Three-databases session (Claude)

Done:
- One resolver, `OasisMainMongo` (Core): connection string and database name come only from the DNA.
- Subscription accounting (`SubscriptionMongoConfiguration`): uses it. `SUBSCRIPTION_MONGODB_*` and `oasis_subscription_accounting` removed. The ledger scope stamp is now the main database name.
- Usage outboxes: interim collections superseded by the holon store, see "Outbox converted to holons" below.
- Gardens (`garden_*`), places credit budget (`place_provider_daily_budget`), OLAND orders (`oland_*`): collections in the main database. DNA key `OLand.MongoDatabase` removed from every DNA copy (parent repo and STAR ODK templates).
- TelegramOASIS: takes the database from its connection string instead of a literal `TelegramOASIS`; collections prefixed `telegram_`.
- Sandbox: `NativeImportDBName` is `OASISAPI_SANDBOX`; Mongo native import in same-database mode reads only `native_import_*` collections (demo seed writes those).
- Release gate (`railway_release_gate.py/.json`, `Initialize-RailwayStagingIsolation.ps1`, `Test-CqlHostedAccountingReadiness.ps1`): staging DB is `OASISAPI_STAGING`; legacy settings are rejected.
- CI: `Scripts/check_single_mongo_database.py` and `.github/workflows/single-mongo-database.yml` fail on a literal `GetDatabase("...")`, a separate Mongo connection or database setting, or a legacy database name in product code (tests are exempt).

Why gardens, places and OLAND stay collections, not holons: gardening needs multi-document snapshot transactions (aggregate plus reward outbox commit together), a 2dsphere geo index, and an atomic daily credit counter (`$inc` with a bound). OLAND orders need unique-claim indexes on parcels and idempotent payment receipts. The holon managers have no equivalent of these atomic multi-document guarantees. Billing and outboxes likewise need unique keys and majority-journaled writes. They stay in the main database with their own prefixed collections. Moving gardens and places onto holons is a larger design change; recorded as follow-up.

Open: dev deploy and health check; staging and production follow with the next release (see ACTIONS-FOR-DAVID, THREE-DATABASES-2026-12-14).

## 2026-12-14 - Outbox converted to holons (Claude subagent, Sonnet 5.5)

Done (Core branch chore/three-databases, then parent gitlink):
- `MongoUsageOutboxStore` is now `HolonUsageOutboxStore` (Core `Services/Subscriptions`), no `MongoDB.Driver`. One holon per operation, id derived from (service, operation id); the operation is one JSON document in the holon metadata plus query projection keys (`UsageOutboxHolonRecord`).
- Begin: create-only revision plus an operation-id unique-key claim in one native conditional unit of work; a duplicate returns false. Every transition is read authority, decide, revision-checked write, retry on `COSMIC_CONCURRENCY_CONFLICT` up to 32 times, then `OUTBOX_CONTENDED` (503). Lists (claim pending, find interrupted, admin snapshot) use metadata queries.
- The store builds a private V2 `HolonManager` pinned to the provider, so production DNA in Legacy HyperDrive mode does not matter. It rejects providers without native conditional units of work and queries.
- Removed: `UsageOutboxConfiguration` collection/connection/database helpers, `Web4UsageLedgerOptions.MongoConnectionString/Database`, outbox index creation, `SUBSCRIPTION_OUTBOX_*` leftovers in the ops doc. `VerifiedMongoIndexes` stays (still used by the ONODE subscription repository).
- Callers: Web4 and local ledger registrations (`UsageOutboxStorage.MainProvider()`), `SubscriptionAdminController`, `SubscriptionLedger.OutboxAdmin`, Core SubscriptionUsage tests, ~25 provider test files via `MongoUsageOutboxStores.Create` (MongoDBOASIS provider helper for tools and tests).
- Core netstandard2.1 build fixed: `OasisMainMongo.cs` excluded there (needs `IConfiguration`).
- Tests: `Core.UnitTests` `HolonUsageOutboxStoreTests` (7) and `NativeResourceAttemptBindingTests` (27) run the real store on a real SQLite file, no server: pass. `SubscriptionUsage.Tests` replica-set suites run in CI (the local replica set on 27029 is not available on this PC).

Open: replica-set Mongo run of SubscriptionUsage.Tests and OutboxAdmin.Tests in CI; drain pending outbox operations from the old collections before dropping them (idempotency records).

## 2026-12-20 - Reconciliation on holons (Claude subagent, Sonnet 5.5)

Done:
- `MongoUsageReconciler` (class name kept, like `MongoSubscriptionUsageRepository`) no longer uses `MongoClient`, `GetDatabase`, `BsonDocument` or an index. Evidence and reports are ledger kinds `UsageExternalReceipts` (`subscription_usage_external_receipts`) and `ReconciliationReports` (`subscription_usage_reconciliation`) in `LedgerKinds.Billing.cs`; audit, buckets, events and overage statements are read through the existing typed kinds. Report ids are the hash of the derived state without the check time (as before), and `CheckedAtUtc` only moves forward.
- Work discovery streams the three sources in (user, month) order and skips to the cursor in memory (no CQL string comparison); `InitializeAsync` and its indexes are gone; DI builds it from `LedgerStore`.
- Tests: the standalone raw-Mongo project `ONODE/SubscriptionReconciliation.Tests` is removed (solution entry and workflow step too); its cases now live in `WebAPI.UnitTests/Subscription/UsageReconciliationTests.cs` on `TestLedger` (replica-set tests, run in the existing WEB4 application unit tests step).
- `Scripts/check_single_mongo_database.py` passes; no hardcoded `oasis_*` database name remains in code, workflows, Docker or Scripts (docs history only).

Open (red line, own raw collections inside the main database, each needs its own conversion to holons): `Mfa/MongoMfaStore` (`AvatarMfa`, `AvatarMfaChallenges`, `AvatarMfaEvents`), `AccessLog/MongoAccessLogStore` (own collection with a TTL index; holons have no TTL, so retention needs a purge pass), `Purge/MongoHolonPurgeStore` (`HolonPurge`, `HolonPurgeAudit`, `AvatarVersionPurge`), `Seal/HolonSealPolicy` (`AvatarHolonSeal`).
Not violations: `SandboxController.SeedNativeDemo` (writes `native_import_*` demo data to the DNA-named native-import database, the approved sandbox database); `ReplicaBaselineRepairCommand` (only lists database names to confirm the reviewed `DBName` exists).

## 2026-12-20 - Security-state stores on holons (Claude subagent, Sonnet 5.5)

Done:
- `MongoMfaStore` (`AvatarMfa`, `AvatarMfaChallenges`, `AvatarMfaEvents`), `MongoAccessLogStore` (`AccessLogEvents`), `MongoHolonPurgeStore` (`HolonPurge`, `HolonPurgeAudit`, `AvatarVersionPurge`) and `MongoHolonSealStore` (`AvatarHolonSeal`) no longer use `MongoClient`, `GetCollection`, `BsonDocument` or an index. Each takes a `LedgerStore`; the eight former collections are ledger kinds in `Services/Subscription/Ledger/LedgerKinds.Security.cs` (keys in `LedgerKeys.Security.cs`). Class names, interfaces and file names are unchanged. `grep` for `GetCollection|MongoClient|MongoDB.` in the four files finds nothing; `Scripts/check_single_mongo_database.py` passes.
- Behaviour kept: MFA challenge consume is single use (revision-checked delete, the loser re-reads and gets `false`), attempt counts never lose an increment, a record save is an upsert; purge schedule, hold and mark-purged each read the entry and write it revision-checked, so a hold is never overwritten by the worker (and the reverse); cancel only touches a pending entry; an empty avatar choice deletes its record; the seal switch defaults off; an access-log batch is one transaction (all or none).
- TTL indexes replaced by bounded purge passes, no new DNA keys: access log (`AccessLogService.PurgeExpiredAsync`, run every 10 minutes by `AccessLogFlushHostedService`, 500 per batch, 10 batches per cycle, only while logging is on and `RetentionDays` > 0) and MFA (`MfaRetentionHostedService`, every 5 minutes, expired challenges and events past `EventRetentionDays`, inert while MFA is off). `IAccessLogStore` gained `PurgeOlderThanAsync` (test fakes updated). DNA doc comments no longer name a collection or TTL index (comment-only, no OASIS_DNA JSON copy changes).
- DI in `Startup.cs`: stores built from the shared `LedgerStore`; `MongoMfaStore` registered once and shared by `MfaService` and the retention worker.
- Tests: `AccessLogTests` (3 new service-level retention tests, pass locally); `SecurityStateHolonNativeTests` (20) and `AccessLogDrainNativeTests` (4, moved from the stale `SubscriptionLedger.ProtocolTests`) run on the replica set, so they skip locally; added to `.github/workflows/our-world-holons-native.yml` (paths, filter, floor 37). Local run: Subscription|AccessLog|Mfa|HolonPurge|HolonSeal 380 passed, 0 failed, 77 skipped.
- Core submodule, branch `chore/three-databases` (078ddd7, pushed): `Tests/SubscriptionUsage` no longer pass a database name to `MongoUsageOutboxStores`; `UsageOutboxTestStores.Create(service)` resolves the holon outbox from the DNA's one database that `TestMainMongo.Use` sets, and the assembly runs test classes serially (they share one process-wide DNA). Parent gitlink and `Docker/oasis-dependency-versions.env` moved together; `validate_railway_dependency_manifest.py --require-gitlinks` OK.

Open: the replica-set tests above have not run yet (first real run is CI; none could run on this PC); `MongoUsageOutboxStores.Create(connection, database, service)` is still used by about 25 provider test files and the OutboxAdmin tool (they name a throwaway test database); old MFA/access-log/purge/seal data in the former collections is not migrated (opt-in features, off by default; migrate before enabling them in an environment that already holds data).

## 2026-12-20 - Holon billing benchmark, PR #651 gate (Claude subagent, Sonnet 5.5)

Decision (David): PR #651 must show the holon ledger does not make billing slower or bigger than the raw-Mongo path it replaced.

Done (compiles; has NOT run, no local replica set):
- New project `ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI.Benchmarks` (console, in `The OASIS.sln`). Its `FrozenRawMongoBaseline/` folder is a labelled frozen copy of `Services/Subscription` and `Services/SubscriptionReconciliation` at commit `7d394d8166` (last raw-Mongo billing code) plus Core's old `VerifiedMongoIndexes` (Core `ba4d9c3`); only used by the benchmark, never by production code (see its README for the exact edits).
- `Program.cs` runs both sides on one local replica set (one throwaway database per side, dropped at the end, loopback only): 10,000 billed requests (authorize, start, settle) plus 200 warm-up across 50 subscribers; p50/p95/p99 per phase; `dbStats`/`collStats` size per 10,000 records (storage + indexes, and raw data size); reconciler run over all 50 accounts for the current month. Writes `results.json` and `results.md`; exit 1 when new minus old p95 is 5 ms or more, or new total size is 2x old or more; exit 2 when the run itself fails.
- Runner: `Scripts/Benchmarks/run_holon_billing_benchmark.sh` (needs `BENCH_MONGODB_URI`). Workflow: `.github/workflows/holon-billing-benchmark.yml` (owned Mongo 8 replica set container like `our-world-holons-native.yml`; runs on PRs touching Subscription, SubscriptionReconciliation, OurWorld, Core, the Mongo provider or the benchmark; uploads the artifact, writes the job summary, posts or updates one PR comment, fails the job when over budget).

Open / unverified until CI: the first real numbers. The frozen baseline compiled against current Core, but its behaviour on Mongo 8 is untested; the benchmark settles with the start step included on both sides, so a `StartAsync` precondition difference would show as a run error (exit 2), not a budget result.

If CI shows OVER BUDGET (fix in Core or the ledger, never a raw collection):
1. Read `results.md`: which phase moved (authorize, start or settle p95) and which collection dominates size.
2. Latency: authorize/settle each commit several holon writes (operation, two buckets, audit, subscription fence). Batch the audit entries and operation projection into one transaction write set (fewer round trips), cache the subscription record revision within a unit of work, and avoid re-reading the aggregate after `ApplyDeltaAsync` (it is loaded twice in `AuthorizeAsync`).
3. Storage: give high-volume kinds (`UsageEvents`, `UsageAudit`) lighter metadata in Core (store the typed payload once, not as both a field set and `PayloadJson`; trim the holon envelope fields they never use) and drop any index the kind does not query.
4. Re-run the workflow (or the script against a local replica set in CI) and keep the table in the PR.

## 2026-12-22 - Benchmark: per-request cost grew with the data (Claude subagent, Sonnet 5.5)

Finding (CI run 51118213696): new path 444 ms per billed request at request 250, 640 ms at 500, 1728 ms at 1750, 2198 ms at 2250, against a steady ~19 ms for the old raw path. Linear growth means some per-request MongoDB operation reads the whole collection. Found by static analysis (no replica set on this PC):

1. `HolonId` has only a PARTIAL unique index (`ux_holon_public_identity_canonical`, filter `ProviderUniqueStorageKey.0` exists, `HolonRepository.Part1.cs`). MongoDB answers a query from a partial index only when the query implies the partial filter. Every identity lookup filters on `HolonId` alone: the ownership read before a write (`ReadHolonGraphAsync`), the native observation `$in` (`HolonRepository.ConcreteConditionalObservation.cs:78`), the write's own lookup (`HolonRepository.Import.cs:122/139`), the revision write lock. Each therefore scanned the whole `Holon` collection, several times per request, and every billed request adds about four holons.
2. `CosmicSession.FindAsync(id)` (the `session.GetAsync` of the ledger) runs as CQL. The Mongo translator emits every predicate as one `$expr` whose operands are wrapped in `$toLower`/`$ifNull`/`$cond` (`MongoCqlTranslator.cs`), which can never use an index, so each ledger read by identity was a full scan too.
3. `CosmicUniqueKey` (claims) had only `_id`. `ApplyUniqueKeyClaimsAsync` (`HolonRepository.UnitOfWork.cs:121-128`) deletes by `{HolonId, Scope}` for every claim and every deleted holon on every write: a full scan of the claim collection per claim.

Fix (Mongo provider, no new collection, no behaviour change):
- `HolonRepository.LookupIndexes.cs`: plain index `cosmic_holon_logical_id_v1` on `Holon.HolonId` and `cosmic_claim_holder_v1` on `CosmicUniqueKey {HolonId, Scope}`, created at activation next to the existing indexes (sync and async). The partial unique index stays as the uniqueness rule.
- `MongoCqlTranslator.IdentitySeek` (+ the inherited-walk narrowing in `MongoCqlTranslator.Ordering.cs`): a top-level `Id ==` or `Id in` predicate also emits a plain `HolonId` equality / `$in` beside the `$expr`, which still decides the match. The empty Guid is excluded (the expression reads a missing id as empty). Stored ids are the lower-case string form (registered `GuidSerializer(String)`), the same form every other lookup in the provider already uses.
- Unit tests `MongoCqlIdentitySeekTests` (4) in the Mongo provider unit tests.

Benchmark diagnostics (`Program.cs`): default `--records` is now 1000 (storage still scaled to 10,000). After every 250 requests and at the end the NEW side runs two extra probe requests (excluded from the measured samples) with the MongoDB server profiler on for that throwaway database, and prints per phase (authorize, start, settle) the commands per request, full collection scans and documents examined, plus the top 10 commands by total server time with plan (COLLSCAN or IXSCAN), documents examined and filter shape. Also saved as `diagnostics.txt` in the artifact. The driver `CommandSucceeded` events could not be used: the ledger's MongoDB client is built inside the storage provider (`MongoDbContext` through `IdleAwareMongo`, which refuses another cluster configurator); the server profiler records the same commands plus the plan, which is what shows a scan.

Open / unverified until CI: that the latency now stays flat (the profiler output in the next run shows it: no COLLSCAN lines and documents examined near 1 per lookup); whether the remaining added p95 is under 5 ms (about 15 round trips per request remain on the new path, see the guidance above); storage ratio with the two new indexes. Not changed: replica-only queries on `CosmicWriteReceipt.HolonIds` (initial baseline admission only).

## 2026-12-22 - Benchmark round 2: two scans left after the index fix (Claude subagent, Sonnet 5.5)

CI run 51139300052 (at fe86115fb6): identity seek and the new indexes worked (`find Holon {HolonId}` and the CQL `Id` reads are IXSCAN, 0 ms), but new p95 was still 622 ms and growing. The profiler named two remaining COLLSCAN shapes, about 130 ms server time per request at 1000 records:

1. `aggregate Holon {$match:{$expr:{$and:[{$gt:[{$size:...}]}...` once per write (3 per request, ~34k docs each): `MongoConcreteTypeStorage.ValidateIntegrityAsync` (`Repositories/MongoConcreteTypeStorage.cs:293`) counts every row that carries a concrete-type locator marker (`HasMarker`, `$size` of the filtered metadata pairs) in the whole `Holon` collection. `CaptureConcreteReadOwnerAsync` (`HolonRepository.ConcreteReadOwner.cs:57`) runs it on every capture, and every write (`ObserveConcreteConditionalAsync`, `HolonRepository.ConcreteConditionalObservation.cs:72`) captures. With nothing enrolled the proof has no layout to prove, yet it still read every holon. Fix: run the whole-layout proof only when the catalog has manifests. A stray locator without an enrolled type is still refused where it is met (`RefuseUnenrolledLocator` on reads, the stored-route check in `HolonRepository.Import.cs` on writes), exactly as the CQL read path already treats the unenrolled case (`skipWhenUnenrolled`).
2. `find Holon {$expr:?}` about 12 per request (~5.7k docs each): the native collection UUID admission (`ValidateReplicaStorageBindingAsync`, `HolonRepository.StorageIdentity.cs:96`, and `AcquireCollectionAsync`, `MongoConcreteTypeStorage.cs`) used the filter `{ $expr: false }`, which MongoDB evaluates per document, so every admission scanned the collection. Fix: `HolonRepository.NoDocuments` = `{ _id: { $in: [] } }`, answered from the `_id` index with no document read; the `collectionUUID` assertion and namespace acquisition are unchanged.

Command count (63 authorize, 30 start, 51 settle per request) is NOT reduced by these two fixes. What is left per write: identity listCollections, the UUID admission, two catalogue finds, a receipt find, a per-holon migration-gate findAndModify, claim deletes (subscription records only), and per CQL read two catalogue finds (`OpenCqlReadSessionAsync` and `CaptureConcreteReadOwnerAsync` each ask `HasEnrolledConcreteTypesAsync`). Each is an indexed or EOF command, but together they are the remaining gap to the 5 ms budget. They cannot be cached safely: another node may enrol a concrete type at any time and the snapshot check is what makes a read refuse a stale layout. A real reduction is a Core change (one catalogue/enrolment read per unit of work shared by the read and the write capture); not done here.

Unverified until CI: that no COLLSCAN remains in the profiler output and p95 stops growing; the p95 gap that the command count leaves. Test: `MongoCqlIdentitySeekTests` gained the `NoDocuments` shape test.

## 2026-12-22 - Benchmark round 3: one enrolment read per unit of work, fewer round trips per write (Claude subagent, Sonnet 5.5)

Tech Lead instruction: about 144 Mongo commands per billed request (authorize 63, start 30, settle 51) cannot meet the 5 ms budget whatever the indexes, so share what a unit of work already knows and batch what is per record. Core PR: NextGenSoftwareUK/OASIS-API-Core branch `perf/unit-of-work-snapshot` (depends on the parent changes; merge together with NextGenSoftwareUK/OASIS#651).

What changed (no behaviour change; every refusal that existed still exists):

1. Core `CosmicUnitOfWorkSnapshot` (`Queries/CosmicUnitOfWorkSnapshot.cs`): one per `CosmicSession`, entered (AsyncLocal) around every session read and around `SaveChangesAsync`, reset when `SaveChangesAsync` ends (acknowledged, refused or failed), never relied on past 30 s, keyed by the owning store object so no store reads another's facts. It only REMEMBERS what a provider read; it never grants anything.
2. Mongo provider `HolonRepository.EnrolmentSnapshot.cs`: the concrete-type catalogue is read ONCE per unit of work as one bounded projection (`ConcreteEnrolmentView`: enrolled roots plus a VERSION, a digest of every root identity and manifest fingerprint, empty when nothing is enrolled). `HasEnrolledConcreteTypesAsync`, `OpenCqlReadSessionAsync` and `CaptureConcreteReadOwnerAsync` all use it, so a CQL read no longer asks twice and later reads of the same unit ask not at all. Outside a unit (no session) every call still reads.
3. Commit-time proof: the write's capture reads the catalogue INSIDE its own transaction (`ReadEnrolmentViewAsync(session)`), and `ConcreteEnrolmentView.Require` compares that version with what the unit's reads saw. A type enrolled (or a manifest remapped) in between throws `MongoConcreteEnrolmentChangedException`, which `MongoTransactionFailure.IsWriteConflict` classifies, so it is reported as `COSMIC_CONCURRENT_WRITE` before any mutation and the ledger re-runs the whole unit with fresh reads (existing `HolonConflictException` path). Same guarantee as before for enrolment after the transaction snapshot (that window is the existing snapshot-isolation limit, unchanged), plus the previously missing check between the unit's reads and its write.
4. Write capture with nothing enrolled (`CaptureConcreteReadOwnerAsync`): identity assertion plus the one catalogue read, then an empty-catalogue owner. No namespace discovery (listCollections), no second catalogue read, no second UUID assertion, no layout proof. With enrolled types the full path is unchanged.
5. `ReadHeldStorageIdentityAsync` remembers the holon collection UUID per database handle instead of calling listCollections on every held owner. The `collectionUUID` assertion still runs on every owner, so a dropped or recreated collection is refused (and the remembered UUID is forgotten on that refusal), never trusted. `CaptureStorageIdentityAsync` (the public identity capture used for replication enrolment) still lists fresh. `ValidateReplicaStorageBindingAsync` makes the same assertion once per transaction (keyed by transaction number, database and UUID); a transaction's namespace assertion cannot be invalidated mid-transaction.
6. `Import`: an observed write reuses the receipt its observation already read in the same transaction (was read twice).
7. Per-record fences: `MongoHolonMigrationFence.AssertUnfencedAsync` touches three or more records with one ordered bulk upsert plus one read of the touched gates (two commands, was one findAndModify each; same validation of every gate); `FenceReplicaInitializationAsync` (non-baseline writes) touches all lineage fences in one ordered bulk command (was one findAndModify each, results unused); `ImportAtomicAsync` writes all inserts and replacements of a write in one ordered bulk command when no record has a concrete payload to move (same acknowledgement checks and messages; bulk duplicate-key and bulk write-conflict errors map to the same error codes as the single-document ones).

Static command count per billed request (3 units: authorize, start, settle; profile shapes of run 51139300052, about 4 holons per write), before 144 (63/30/51) to about 75:

| Command | Before | After |
|---|---|---|
| CosmicConcreteTypeCatalog finds | 36 (2 per CQL read, 2 per write) | 6 (1 per unit's first read, 1 per write) |
| listCollections (identity, namespaces) | 6 | 0 |
| collectionUUID assertion finds | 9 | 3 |
| CosmicWriteReceipt finds | 7 | 4 |
| CosmicMigrationRecordGate findAndModify | 12 | 6 (bulk + read per write) |
| CosmicHolonLineageFence findAndModify | 12 | 3 |
| holon insert/replace commands | about 12 | 3 |

Not reduced, and why it stays above the 5 ms budget by this route alone: 15 CQL aggregates (the ledger's own reads), 12 Core authority reads (`ReadWriteAuthorityAsync` per saved holon, outside the transaction: batching needs a provider batch authority read, a separate change), the receipt/fence/claim/commit commands (about 14 per write: parent and part receipts, schema marker, operation fence, claims, commit). Reaching "well under 30" needs fewer ledger reads per request and a batched authority read, not more caching.

Tests: Core `CosmicUnitOfWorkSnapshotTests` (scope, per-owner isolation, reset on SaveChanges even when refused, age bound), provider `MongoConcreteEnrolmentSnapshotTests` (version digest, first fact recorded, concurrent enrolment and remapped manifest refused as a write conflict, retry after reset accepted). The bulk write paths, the identity cache and the gate batching are covered only by the CI benchmark and the real-Mongo integration runs (no local Mongo).

Unverified until CI: the new commands-per-request numbers in the profiler output (expect roughly 75), that no behaviour regressed in the real-Mongo integration tests (enrolled concrete types, replication, migration fence), bulk write error mapping against a real server (duplicate key, write conflict inside a transaction), the latency effect.

## 2026-12-23 - Pending requirement from security PR 716 (H1), from the Tech Lead
When this branch meets PR 716, `HolonOLandOrderStore` must implement `IOLandOrderStore.Reverse(id, from, to, releaseParcels, token)` (reference: `MongoOLandOrderStore.Reverse` at a600ad28ca on fix/billing-and-orders, line ~156). Parcel claims are kept when `OLandOrder.HoldsMintedToken(order.MintState)` is true (submitting, minted, needs_reconciliation), so a refund or dispute never frees a parcel whose token exists. Needs a native (real holon) test in `OLandHolonOrderStoreNativeTests`. Not done yet: PR 716 is not in this branch, so the interface does not have `Reverse` here.

## 2026-12-23 - Benchmark result, commit 68ee6ed993 (CI run 51169572298, 1,000 requests per side, local Mongo 8 replica set)
Replica-set tests (run 51169572300) and gitleaks (51169572374) passed. The benchmark ran to completion and FAILED the budget.

| Metric | Old raw Mongo | New holon ledger | Difference | Budget | Result |
|---|---|---|---|---|---|
| Request p50 (ms) | 13.93 | 94.94 | +81.01 | n/a | n/a |
| Request p95 (ms) | 18.98 | 123.01 | +104.03 | < 5.0 added | FAIL |
| Request p99 (ms) | 22.19 | 143.03 | +120.84 | n/a | n/a |
| Authorize p95 (ms) | 8.00 | 58.96 | +50.96 | n/a | n/a |
| Start p95 (ms) | 3.79 | 18.06 | +14.27 | n/a | n/a |
| Settle p95 (ms) | 7.20 | 47.80 | +40.61 | n/a | n/a |
| Storage per 10,000 records, data + indexes | 1.64 MiB | 364.73 MiB | x222 | < x2.0 | FAIL |
| Storage per 10,000 records, uncompressed | 73.91 MiB | 1585.67 MiB | x21.5 | n/a | n/a |
| Reconciler, 50 accounts (s) | 0.53 | 28.95 | x54.5 | none set | n/a |

Progress vs earlier runs: no collection scans left, latency is flat with record count (was 412/622 ms p50/p95 and growing), commands per request 144 -> 100 (authorize 46, start 19, settle 35).
Where the rest goes: per request about 36 KB on disk, of which CosmicWriteReceipt 18.5 KB (every unit stores its result JSON, 3 units per request) and Holon 16.5 KB (about 4 holons, each carrying the document JSON plus projected metadata). Latency is about 100 commands per request, each a round trip; 5 ms added is not reachable by trimming commands alone.
Options for the Tech Lead (all keep holons, none uses raw collections): (1) fold authorize, start and settle into fewer units of work (usage batching: one transaction per billed request, receipts per request instead of per phase); (2) slim write receipts for ledger kinds (no ResultJson, fingerprint only) and drop the duplicate projected metadata for high-volume kinds (UsageEvents, UsageAudit); (3) reconcile from a per-month summary holon instead of streaming every event; (4) agree a realistic budget for a holon ledger (for example 25 ms added p95, 10x storage) if David accepts the cost of the red line.
