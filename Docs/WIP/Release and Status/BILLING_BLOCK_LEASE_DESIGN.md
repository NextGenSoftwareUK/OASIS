# Billing block leases: one-page design

Claude side session, 23 December 2026. Replaces the per-request holon ledger in PR #651 (deep audit finding 4). Not built yet.

**Targets:** under 10 KB uncompressed and under 10 MongoDB commands per billed request, p95 within +25 ms of today, reconciler balances. All data is holons.

## Holons

| Holon | One per | Holds |
|---|---|---|
| Account (the existing subscription record) | account | plan, status, caps, `AuthorizationVersion` (the fence) |
| Usage month bucket (exists) | account, month | settled counters, day counters, and `held` (amounts out on leases) |
| Lease | account, node | size, held amounts, plan snapshot, fence version, expiry. Updated in place, not one per block |
| Settlement | settled block | lease id, sequence, the operations (id, time, meter, endpoint, service, outcome, units). Never updated |

## Flow

1. **Acquire** (one unit of work): read account and bucket, pick a size (start 100), add it to `held`, write the lease with the current `AuthorizationVersion`. Also load the account's recent settlement ids for replay detection.
2. **Authorize, start, settle** happen in memory on the node. The only database command per request is one indexed read of the account's `AuthorizationVersion`. If it changed, the node settles what it has, drops the lease and acquires again, so a Stripe or admin change applies to the next request, as today.
3. **Settle the block** (one unit of work): revision-checked bucket update (settled up, `held` down), settlement holon insert, lease update. Triggers: block full, lease expiry, fence change, midnight or month end, shutdown.

Expected about 1.1 commands and about 150 bytes per request on a busy account.

## Never overspend

- Size = min(100, what is left of each limit after settled and `held`): monthly and daily requests, budget, overage cap. Near a limit it shrinks to 1. Because `held` is updated with a revision check, two nodes cannot take the same headroom.
- A lease never crosses a day or month boundary.

## Crash

Unsettled operations are free to the customer (at most one block per account per node). The lease expires and the next acquire returns its `held` amounts. Settlement is keyed (lease id, sequence), so a retry cannot count twice, and a node cannot settle an expired lease.

## What does not use a lease

Operations with their own external money (AI provider cost, native chain fees, delegated grants, app request charges) keep a per-operation record with its receipts, because losing one costs the platform real money. Leases cover requests whose only meter is the count. These money operations also keep the durable outbox; leased requests do not write it.

## Reconciler

For each account and period: bucket settled counters = sum over settlement holons plus per-operation records; `held` = sum over unexpired leases. Any difference is reported.

## Readings

Usage figures lag by at most one unsettled block; the node adds its own unsettled count to what it returns.

## Risk to decide before build

A quiet account (one or two requests per lease) pays a whole acquire and settle for them. With today's write receipts (about 16.6 KB per holon write) that is about 100 KB, far over 10 KB. So the build needs both: (a) a long lease life (15 minutes, settled at expiry) and (b) slim write receipts for ledger holons (log item R5). Even then an account making one request a day stays near the cost of one cycle. The target should be read as an average over traffic, and CI should measure both a busy account and a quiet one.

## CI proof

Against a CI MongoDB: commands and uncompressed `dataSize` per request (busy and quiet), p95 added latency, two nodes racing for the last headroom, fence change mid-block, node killed mid-block, reconciler balanced after each.
