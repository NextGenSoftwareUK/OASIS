# Three databases work log

Rule (David, 14 Dec 2026, AGENTS.md "Only three databases"): one Mongo database per environment, named only by `MongoDBOASIS.DBName` (`OASISAPI_DEV`, `OASISAPI_STAGING`, `OASISAPI_LIVE`; the public sandbox keeps `OASISAPI_SANDBOX`).

## 2026-12-14 - Three-databases session (Claude)

Done:
- One resolver, `OasisMainMongo` (Core): connection string and database name come only from the DNA.
- Subscription accounting (`SubscriptionMongoConfiguration`): uses it. `SUBSCRIPTION_MONGODB_*` and `oasis_subscription_accounting` removed. The ledger scope stamp is now the main database name.
- Usage outboxes (Core `UsageOutboxConfiguration`, `MongoUsageOutboxStore`): one collection per service, `subscription_usage_outbox_v1_web4..web10`, in the main database. `SUBSCRIPTION_OUTBOX_*` removed. Operator tool `SubscriptionLedger.OutboxAdmin` reads the DNA.
- Gardens (`garden_*`), places credit budget (`place_provider_daily_budget`), OLAND orders (`oland_*`): collections in the main database. DNA key `OLand.MongoDatabase` removed from every DNA copy (parent repo and STAR ODK templates).
- TelegramOASIS: takes the database from its connection string instead of a literal `TelegramOASIS`; collections prefixed `telegram_`.
- Sandbox: `NativeImportDBName` is `OASISAPI_SANDBOX`; Mongo native import in same-database mode reads only `native_import_*` collections (demo seed writes those).
- Release gate (`railway_release_gate.py/.json`, `Initialize-RailwayStagingIsolation.ps1`, `Test-CqlHostedAccountingReadiness.ps1`): staging DB is `OASISAPI_STAGING`; legacy settings are rejected.
- CI: `Scripts/check_single_mongo_database.py` and `.github/workflows/single-mongo-database.yml` fail on a literal `GetDatabase("...")`, a separate Mongo connection or database setting, or a legacy database name in product code (tests are exempt).

Why gardens, places and OLAND stay collections, not holons: gardening needs multi-document snapshot transactions (aggregate plus reward outbox commit together), a 2dsphere geo index, and an atomic daily credit counter (`$inc` with a bound). OLAND orders need unique-claim indexes on parcels and idempotent payment receipts. The holon managers have no equivalent of these atomic multi-document guarantees. Billing and outboxes likewise need unique keys and majority-journaled writes. They stay in the main database with their own prefixed collections. Moving gardens and places onto holons is a larger design change; recorded as follow-up.

Open: dev deploy and health check; staging and production follow with the next release (see ACTIONS-FOR-DAVID, THREE-DATABASES-2026-12-14).
