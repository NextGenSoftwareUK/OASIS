# Billing on holons: what is still on raw MongoDB collections

Billing builder (Claude), 24 December 2026. Source: `origin/Development` 7b32956258 or later, compared with OASIS#651
(`claude/three-databases-c84c7a`, reference only). Read from code; nothing here has been built or run.

**Done: 1/10 areas** (MFA state). Each area moves reads and writes in one PR: no raw collection left, no double write, no fallback, no data to move.

| # | Area | Raw collections on Development (`subscription_` prefix omitted) | In #651's holon ledger | New on Development since #651 | Tests needed (real database) |
|---|---|---|---|---|---|
| 1 | Ledger foundation | none | `Ledger/` (LedgerStore, LedgerSession, kinds, keys), Core revision history opt-out | nothing | unit of work commits all or nothing; a retried commit applies once |
| 2 | **Money core** | usage_events, usage_buckets, usage_audit, usage_receipts, usage_external_receipts, usage_grants, usage_grant_buckets, platform_exposure, platform_exposure_totals, platform_exposure_state | all except the three exposure collections | exposure holds (ca9724597e, 7bc3b15529); grant charge includes the per-call fee and is stored (04de0b8a48, eebc4110e7); Stripe ledger scope; new plan budgets (e8e9db823e) | simultaneous charges never pass a limit, grant budget or exposure cap; retried settle charges once; hold moves to exposure once |
| 3 | Subscriptions and orders | records, orders, billing_audit, app_accounts | yes (Subscriptions, Orders, BillingAudit, AppAccounts) | app resolved once per request (f12d08b85b, 50b6656970) | two activations or orders give one record |
| 4 | Checkout and release | billing_audit (checkout events and slot) | partly (BillingAudit; no release) | release on refusal, allowed return origins, release decided on the order record (a8c4fd4f19, eebc4110e7) | two checkouts give one open slot; release and provider completion race |
| 5 | Paid overage | overage_statements, overage_adjustments | yes | consent rules, invoice retry (d687ad47a4) | two workers raise one invoice; failed payment stays blocked |
| 6 | Reconciliation | usage_reconciliation, usage_aggregates (read) | ReconciliationReports | exposure totals must reconcile | report matches the ledger after concurrent load |
| 7 | Opening balance and migration | usage_migrations, usage_legacy_archive, usage_aggregates | UsageMigrations | nothing | marker written once |
| 8 | MFA state | moved into Core on Development | superseded | done on Development | covered in Core |
| 9 | Other stores in the same folders | private_bootstrap_authority, usage_notification_settings, provider_daily_budget (Places) | NotificationSettings only | check each against Core holon stores | per store |
| 10 | Telegram provider (not billing; added by the Tech Lead, 28 December) | its own database `TelegramOASIS`: telegram_avatars, telegram_groups, achievements, oasis_avatars, oasis_holons (`TelegramOASISProvider.cs`) | no | after areas 1-9 and BU-1 to 3; start from 44b6bb5dbe | Telegram links, groups and achievements saved and loaded through the managers; no MongoDB client left in the provider. Nothing in WEB4 or the boot loader creates this provider or `TelegramBotService` (read from the code, 28 December), so no live links are at risk; no old data moved |

Outside this track: `oland_*` collections (moved by OASIS#774), access log, holon purge and seal stores (in #651, not billing;
owner to be confirmed).

## Order, and what the code forces
Areas 1 and 2 must come first and area 2 cannot be split: usage events, buckets, grants and exposure holds are written in **one
transaction** (`ApplyDeltaAsync`, `ApplyGrantDeltaAsync`, `ResolvePlatformExposureAsync`). Moving grants or holds alone would need
a transaction across raw collections and holons, or a double write. Area 1 can merge on its own (no behaviour change). Then 3, 4, 5, 6, 7, 9.
The Stripe ledger scope is a value stamped on records, not a store; it moves with area 2.

## Capability needed from Core
Atomic unit of work over several holons with unique claims and revision checks (present: `HolonManager` transactions used by
`LedgerStore`); current-version-only history for transient ledger holons (OASIS-API-Core#76, not merged; the Mongo provider
side is on #651). Speed: #651's last benchmark met the storage budget and missed the latency budget, so every PR reports
before and after timings and the month-bucket layout from #651 is carried over.

**Correction and progress, 24 December:** the profiler counts every item of a bulk write, so "91 commands" is database operations, not round trips. The repeated per-holon read is now one read (OASIS#821). Lock fix OASIS#818, index OASIS#819 (needs David's yes at release: it builds an index on production), flaky test OASIS#823. All drafts, none verified by CI yet; before/after benchmark queued (run 51641902197).
