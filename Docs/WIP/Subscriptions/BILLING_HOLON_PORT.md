# Billing on holons: what is still on raw MongoDB collections

Billing builder (Claude), 24 December 2026. Source: `origin/Development` 7b32956258 or later, compared with OASIS#651
(`claude/three-databases-c84c7a`, reference only). Read from code; nothing here has been built or run.

**Done: 1/9 areas** (MFA state). Each area moves reads and writes in one PR: no raw collection left, no double write, no fallback, no data to move.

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

## Timing
The foundation benchmark (`ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI.Benchmarks`, on #816) makes the same record reads and writes as holons but skips the billing repository's validation. It can only rule the port out or show it could be fast enough. The finished money core is timed again before it merges. No figures yet: not run.

### First figures, 24 December 2026: holons are slower
One charge (authorize, start, settle under a delegated grant), Release build, one local replica set capped at 2 GB, 1,000 charges each, none failed.

| At once | Raw collections, median / p95 ms | Holons, median / p95 ms |
|---|---|---|
| 1 | 32.2 / 46.4 | 95.5 / 195.5 |
| 50 (50 different accounts) | 131.0 / 148.8 | 2575.1 / 3000.9 |

The money core is on hold until holons are at least as fast as the raw collections. The fix goes into Core and the Mongo provider.

## Why holons are slower: profile, 24 December 2026 (local replica set, same benchmark)

| Path | Commands per charge | Server time | Client CPU, 1 at once | Client CPU, 50 at once | Wall time, 50 at once |
|---|---|---|---|---|---|
| Raw collections (today) | 40 | under 6 ms | 0-16 ms | 5-8 ms | 116-250 ms |
| Holons | 91 | under 10 ms | 31-62 ms | 141-218 ms | 1,800-3,200 ms |

- **The cost is CPU in our own process, not the database.** Ledger conflict retries: 0. Minimum threads 200 and pool 30 to 200 made no difference.
- **Shared lock (biggest cause):** 27% of busy time was waiting on locks, 77% of that in HyperDrive's AdvancedAnalyticsEngine and AIOptimizationEngine. Every storage operation in OASIS took a process-wide lock and re-scanned seven days of history or copied 10,000 entries, so a live node also slows the longer it runs. Production runs the same code. Fix: OASIS#818 (and Core branch `fix/hyperdrive-recording-cost-master` for production). Not yet compiled locally (the compiler crashes on this PC); CI decides. Before/after timing is still to be measured, including with seven days of history loaded.
- **Write and read concern:** the same on both sides (majority, journalled, primary).
- **Missing index on today's path:** every charge scanned all of `subscription_usage_events` for legacy rows. Fix: OASIS#819. The collection holds one document per metered operation (roughly 1-2 KB each, so about 1-2 GB per million); its real production size has not been read. The app's existing createIndex right is enough. Production not touched.
- **Next:** about 30 holon re-loads per charge, then about 27 COSMIC fence and gate updates (fences change only with a written reason why atomicity and crash safety still hold).

## Area 2 (money core): plan, 28 December 2026 (billing builder)

Branch `holon-billing/money-core`, started from the reviewed #842 commit 0837e5f620. The old `ledger-foundation` branch is not replayed: each piece is read against current code and brought over only if still right.

**Order**
1. Core: the unit-of-work snapshot and bounded counter from the old Core branch, if today's Core does not already cover them.
2. `Services/Subscription/Ledger/` on the holon store (no store named; one unit of work holds the balance, the reservation and the counted mark, so they move together at takeover).
3. Usage events, month and day buckets, audit, receipts, delegated grants and platform exposure become holons; the raw collections and their repository code go in the same change. No double write, no fallback.
4. Tests on a real replica set in CI: two requests at once, a crash between steps, a repeated request and a month change, each charging exactly once.

**Live balances (no old data is moved)**
- Month and day allowances reset by themselves. Release this area only at 00:00 UTC on the 1st of a month, with metering paused across the switch, so no allowance resets early.
- Before that release: no open reservation, and no settled overage still waiting for its invoice.
- Delegated grants outlive a month and repeated-request records would be forgotten. Both need a count from live (David's yes to read it). If there are none, nothing is lost; if there are, the choice is David's before release.
- Plans, subscriptions and orders (area 3) are not touched.

**What "metering paused" means for callers.** Usage metering is switched off (`SUBSCRIPTION_USAGE_ENABLED` not true on WEB5 to WEB10, `PREPARED_STORAGE_ADMISSION_JSON` unset on WEB4), so requests run as normal, nothing is reserved and nobody is charged. It does not mean the ledger being unreachable: that answers 503. While paused, plan limits and account-suspension checks made at admission are off too, so the window is kept short. Routes that require storage admission are unavailable during it. To be proved in CI with the switch off before release. Not ready for 1 January; aim for a later month.

**Read-only count before release** (not run; David is asked once the code passes). `mongosh`, against the live database, `secondaryPreferred`:

```js
const now = new Date();
printjson({
  activeGrants: db.subscription_usage_grants.countDocuments({ RevokedAtUtc: null, ExpiresAtUtc: { $gt: now } }),
  operationsByStatus: db.subscription_usage_events.aggregate([{ $group: { _id: "$Status", n: { $sum: 1 } } }]).toArray(),
  receipts: db.subscription_usage_receipts.estimatedDocumentCount(),
  unbilledOverage: db.subscription_usage_events.countDocuments({ Status: "settled", PaidOveragePricingVersion: { $ne: null }, BillingStatementId: null,
    $or: [ { SettledRequestOverageUsd: { $gt: NumberDecimal("0") } }, { SettledAiOverageUsd: { $gt: NumberDecimal("0") } }, { PersonalAiCorrectionUsd: { $gt: NumberDecimal("0") } } ] }),
  unbilledAppOverage: db.subscription_usage_events.countDocuments({ Status: "settled", PooledAppId: { $ne: null }, AppBillingStatementId: null })
});
```

## What is left before the billing release can be tested in full (28 December 2026): 1/14 done

Release is at 00:00 UTC on the 1st of a month, not January 2027, so 1 February 2027 at the earliest.

| # | Item | State | Blocked by |
|---|---|---|---|
| 1 | MFA state (area 8) | done, on Development | |
| 2 | #842 (mint limits) on Development | open, **GitHub reports merge conflicts** | conflicts, then its checks |
| 3 | Bring `holon-billing/money-core` up to date | not started | item 2 |
| 4 | Ledger foundation (area 1) | built on `money-core`, not merged | item 3 |
| 5 | Money core (area 2) | foundation and batched reads only; repository code not ported | nothing (own work) |
| 6 | Subscriptions and orders (area 3) | not started | item 5 |
| 7 | Checkout and release (area 4) | not started | item 6 |
| 8 | Paid overage (area 5) | not started | item 6 |
| 9 | Reconciliation (area 6) | not started | item 5 |
| 10 | Opening balance and migration (area 7) | not started | item 6 |
| 11 | Other stores in the same folders (area 9) | not started | item 5 |
| 12 | Settle after the reply, not before it | not started (see below) | Tech Lead and reviewer |
| 13 | Count of live grants, open reservations and unbilled overage | query written above, not run | David's yes to read live |
| 14 | Full real-database tests, timings, reviewer and Warp | not started | items 4 to 12 |

**Settlement today waits before the reply.** All seven WEB APIs use Core `Web4UsageLedgerMiddleware` (WEB4:
`Startup.cs:1171`). It buffers the response, awaits settlement (line 158) and only then sends it (line 163). A slow billing
store delays the reply, and a failed settlement returns 503 `SETTLEMENT_PENDING` although the work was done. Proposed:
before the reply, save only the measured outcome on the durable queue; send the reply; then settle, with the settlement
worker retrying. Nothing is lost or charged twice, and the allowance stays reserved until settled. It changes one thing
callers can see: `X-OASIS-Usage-Settlement` would read `pending`, not `settled`.

**Money core port, started 28 December 2026** (branch `holon-billing/money-core-port`, does not compile yet). The #651
holon repository was merged three ways onto current code (base `7d394d8166`): areas 2 to 7 come across together, with
conflicts in only a few places. Still to do: the remaining conflicts (checkout release, overage scope, the main
repository), platform exposure (new since #651, still on raw collections), the callers outside `Services/Subscription`
(Startup, admin and sandbox controllers, reconciliation) and the tests.

**Port progress, 28 December (end of first pass).** Repository conflicts resolved, platform exposure ported to holons,
grants, controllers and most tests brought across. Left before it can compile and be tested: merge conflicts in
`MongoUsageReconciler.cs` (its new exposure-aware checks, onto holons) and in five test files (`DelegatedGrantLedgerTests`,
`LedgerTests`, `PaidOverageLedgerTests`, `PaidOverageStripeSandboxTests`, the protocol test project file); then the first
CI compile.

## Where this stands now (28 December 2026)

The sections above are the history of the port. Current work is on branch `billing/settle-after-reply`, not `money-core` or
`money-core-port`, and the "Left before it can compile" list is out of date. For what is built, what has and has not been
compiled or tested, and what is open, read `BILLING_WORK_LOG.md`.
