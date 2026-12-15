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
