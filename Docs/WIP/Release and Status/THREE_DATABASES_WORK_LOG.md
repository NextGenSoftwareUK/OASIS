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
