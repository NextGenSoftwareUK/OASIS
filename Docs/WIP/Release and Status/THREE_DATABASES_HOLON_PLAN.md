# All data as holons: plan (Three-databases session, Claude, 14 Dec 2026)

Red line (AGENTS.md, David): no raw Mongo collections, not even inside the main database. This replaces the interim "prefixed collections" step in PR #651 (held, will not merge as is).

## What Core already has (found 14 Dec)
- `CosmicSession` (Core/Queries): POCO holons, `Add/Attach/SaveChangesAsync`, native transactions, `HasUniqueKey<T>(scope, selector)` (unique claims inside the same native transaction, COSMIC_UNIQUE_KEY_CONFLICT), queries (`Query<T>`, indexed reads, aggregates, grouped).
- `ConditionalHolonUnitOfWorkRequest` + `OASISHyperDrive.ExecuteConditionalUnitOfWorkAsync`: saves and deletes in ONE native transaction, per-holon `ExpectedRevisionId` conditions (optimistic revision checks), unique-key claims, deterministic operation ids (idempotent receipts). Needs a provider implementing `IConditionalHolonUnitOfWorkStorageProvider` (Mongo does; replica set required).
- `ICosmicUniqueKeyStorageProvider.FindUniqueKeyHolderAsync` for lookup by alternate key.
- B4 messaging (PR #595) adds `HolonManager.UpdateSystemRecordAsync` for revision-checked system writes; check it is on Development before use.

## Mapping
| Today (raw collection) | Holon design | Core capability |
|---|---|---|
| Usage outbox (`subscription_usage_outbox_v1_*`, unique operation id, leases, state transitions) | `UsageOutboxOperation` holon, id = operation id; transitions via revision-checked conditional writes | unit of work + revision condition |
| Subscription ledger (records, usage, audit, receipts, checkout journal, grants, app accounts: ~30 files in `Services/Subscription`, `$inc` balances, snapshot transactions, unique indexes) | one holon type per collection; balance changes and audit rows in one unit of work; unique keys for idempotency ids | unit of work + HasUniqueKey + revision condition |
| Gardens (plants, gardeners, care, reward outbox; 2dsphere `location`; transaction) | holons per aggregate; planting + reward outbox in one unit of work; gardener aggregate revision-checked | unit of work + revision condition; geo nearby query is a likely Core gap |
| Places credit budget (daily counter, `$inc` bounded) | one holon per pool/day; reserve = revision-checked read-modify-write with retry (bounded by limit) | revision condition |
| OLAND (orders, parcel claims unique, payment receipts) | order holons; parcel claim = unique key claim; receipts keyed by payment id unique key | HasUniqueKey + unit of work |

## Likely Core gaps to add properly (review each with a fresh Sonnet High)
1. Geo-near query on a holon field for gardens (check Core/Queries for spatial predicates first; none found by name).
2. A small helper for bounded atomic counters over revision-checked updates (retry on conflict).
3. Billing: check money precision/decimal handling and query shapes in the COSMIC layer before moving ledger reads.

## Order (Tech Lead, 14 Dec)
1. Core capabilities. 2. Billing and outboxes (staging/prod depend on them). 3. Gardens, places, OLAND. One PR, all holons; tell the Tech Lead before it is ready to merge.

## Progress (done/total)
Survey 1/1. Core gaps 0/3. Outboxes 1/1 (code done, CI replica-set run pending). Billing ledger 0/30 files. Gardens/places/OLAND 0/3. Tests, docs 0/3.

## Review notes carried into the holon work (Sonnet High review of the interim billing change)
- Ledger scope (`oasis_ledger_scope`) is now DBName: old-scope Stripe objects are ignored (confirm no live Stripe objects before prod); release gate must assert staging and prod DBName differ; local runs sharing OASISAPI_DEV share a scope.
- Validate MongoDBOASIS.DBName eagerly at WEB4-WEB10 startup (clear failure, not a 500 from a singleton).
- Drain pending/executing/recovery-required outbox operations before dropping old outbox databases (idempotency records).
- Check nothing enumerates the whole database (CQL "Ask your data", native import) now that more data shares it.

## State at pause (14 Dec 2026, weekly usage 86%, ceiling 88%)
Batch 1 (Core gaps) was stopped mid-way: WIP committed on Core branch chore/three-databases (HolonManager-BoundedCounter.cs, GeoHelper.cs change, tests/CosmicBoundedCounterTests.cs in Core.UnitTests): unfinished and untested. Geo-near query and decimal-precision test not started. Resume the builder agent or start a fresh one with the batch 1 brief (see plan above). Nothing in billing/outboxes/gardens/places/OLAND is converted; PR #651 is the held interim step. Progress: 1/8 steps.

## State at second pause (15 Dec 2026, owner said "pause all")
Done 3/8: survey, Core gaps (bounded counter `HolonManager.AddToBoundedCounterAsync`, `GeoHelper.OrderByDistance`; geo predicate and decimal precision already existed), usage outbox on holons (`HolonUsageOutboxStore`, Core b35f897, parent 8ad423b948; replica-set suites run only in CI).
Partial, on branch `wip/three-databases-partial` (uncommitted work of stopped builders, not verified to compile): billing foundation (BootstrapAuthority, repository base/Migration, Startup) and gardens/places/OLAND (HolonOLandOrderStore, GardenService, GeoapifyPlaceSource, tests, workflow our-world-holons-native.yml). Owner deferred gardens/places/OLAND until after the weekly reset (20 Dec).
Not started: billing partials (b),(c),(d) per the surveyor's split (foundation+BootstrapAuthority; usage/billing partials; grants/app accounts/overages/pool/sandbox; reconciler, callers, tests, DI), Telegram, sandbox import follow-up, holons-only CI check against raw GetCollection/MongoClient, final Sonnet High review, rework PR #651.

## State 20 Dec 2026 (continuation session)
Done: Core gaps, usage outbox, billing ledger (all Services/Subscription partials), reconciler, gardens/places/OLAND edits (compile; replica-set tests run only in CI), hardcoded extra database names removed from code/workflows (check_single_mongo_database.py passes). Unit tests: Subscription|Reconcil|Garden|Place|OLand 367 passed, 0 failed, 62 skipped (replica-set native tests: first real run is CI).
Open (red line, same DBName but own raw collections): Mfa/MongoMfaStore, AccessLog/MongoAccessLogStore (TTL needs a purge pass), Purge/MongoHolonPurgeStore, Seal/HolonSealPolicy. Core submodule Tests/SubscriptionUsage still pass a database name to MongoUsageOutboxStores. Before prod: drain old outbox operations, confirm no live Stripe objects under the old ledger scope.
Progress: 7/9 (remaining: the four raw stores; CI green on replica-set tests).
CI: pushed 20 Dec for the replica-set native tests (first real run).

## State 20 Dec 2026 (security-state stores)
Done: Mfa, AccessLog, Purge and Seal stores are on holons (ledger kinds, bounded retention passes instead of TTL indexes, replica-set tests added to the our-world-holons-native workflow). Core SubscriptionUsage tests no longer pass a database name (Core chore/three-databases 078ddd7, gitlink and manifest updated). Red-line raw collections left in these stores: 0/4.
Open: CI green on the replica-set tests (first run); provider test files still call `MongoUsageOutboxStores.Create(connection, database, service)` with a throwaway test database; drain old outbox operations and confirm no live Stripe objects under the old ledger scope before prod.
Progress: 9/9 conversions done in code; CI verification pending.

## State 20 Dec 2026 (holon billing benchmark)

PR #651 gate added: `ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI.Benchmarks` compares the frozen raw-Mongo billing path with the holon ledger (latency p95 under +5 ms, storage under 2x, reconciler time reported), runner `Scripts/Benchmarks/run_holon_billing_benchmark.sh`, workflow `.github/workflows/holon-billing-benchmark.yml`. Compiles; first run is in CI. Over-budget fixes belong in Core (see the work log entry of the same date).
