# Billing block leases: one-page design

Claude side session, 23 December 2026. Reviewed by the Tech Lead (Opus 5.6) and approved with changes, which are included. Replaces the per-request holon ledger in PR #651 (deep audit finding 4). Not built yet. Ships behind a DNA switch that stays off; the code needs an Opus review before it merges.

**Targets:** under 10 KB uncompressed and under 10 MongoDB commands per billed request as an average over a stated traffic mix, p95 within +25 ms of today, reconciler balances. Busy and quiet accounts are also reported separately, before and after receipt expiry. All data is holons.

## Holons

| Holon | One per | Holds |
|---|---|---|
| Account (the existing subscription record) | account | plan, status, caps, `AuthorizationVersion` (the fence) |
| Usage month bucket (exists) | account, month | settled counters, day counters, and `leases`: one entry per node (size, held amounts, plan snapshot, fence version, sequence, expiry) |
| Settlement | settled block | node id, sequence, the operations (id, time, meter, endpoint, service, outcome, units). Never updated |

No separate lease holon. Acquire is 1 write; settle is 2 (bucket and settlement).

## Flow

1. **Acquire**: revision-checked bucket update that adds or renews this node's entry. Load the account's recent settlement ids.
2. **Authorize, start, settle** happen in memory. The only command per request is one indexed read of `AuthorizationVersion`. If it changed, settle, drop the entry, acquire again.
3. **Settle the block**, one unit of work: update the bucket (settled up, entry's held down or removed) and insert the settlement. Triggers: block full, entry near expiry, fence change, midnight or month end, shutdown.

## Limits, and no false refusals

- Size = min(100, what is left after settled and held). Revision checks stop two nodes taking the same headroom.
- Near a limit (less than four full blocks left), lease at most a quarter of what is left (minimum 1), for at most 1 minute. Otherwise entry life is 15 minutes.
- If only held amounts block a request, do not refuse yet: bump the fence (recall), so holders settle, then retry within a bounded time (2 s, then refuse).
- An entry never crosses a day or month boundary.

## Retries and clocks

- The same operation id can reach two nodes before either settles. In the settlement unit of work, ids already held by another settlement of the period are dropped, so it counts once.
- Expiry is judged by database time. A node stops using its entry 30 s before expiry; nobody reclaims it until 30 s after.

## Shutdown and crash

- Settle every block on graceful shutdown and before a Railway sleep or redeploy, within a time limit, so routine deploys give nothing away.
- In a crash, unsettled operations are free (at most one block per account per node). The next acquire after expiry plus 30 s removes the entry. Report the count lost: the entry's size is the upper bound.

## What never uses a lease

Operations with their own external money (AI provider cost, native chain fees, delegated grants, app request charges) keep a per-operation record with its receipts and the durable outbox. Leases cover requests whose only meter is the count.

## Reconciler and readings

Bucket settled = sum of settlements plus per-operation records; held = sum of unexpired entries. Differences are reported. Usage figures lag by the unsettled block; the node adds its own.

## Ledger write receipt expiry (proposal, NOT switched on until reviewed)

R5 (slimmer receipts) is not built. Instead, `CosmicWriteReceipt` documents written for usage bucket and settlement holons only would get an expiry date, once (a) every replication delivery for that write is acknowledged and (b) 24 hours have passed (far longer than an entry's life and any settle retry). A TTL index then removes them.

Who reads a receipt today, so what must survive:

| Reader | Needed after expiry? |
|---|---|
| Replaying a conditional write with the same operation id | No. Settlement is made idempotent by the settlement's unique key (node, sequence) |
| Parent and child receipts of a unit of work | No, same window |
| Write preparation reconciliation, concrete-type observation replay | No for ledger holons (no preparation, no concrete enrolment). Refuse expiry if either applies |
| HyperDrive replica evidence and initialization outcome (`ReplicaReceipt`, `ReplicaRecovery`) | **Yes** until every destination has acknowledged |
| Replica baseline admission: "a retained receipt names this holon" means it has history | **Yes.** Without it an old holon could be admitted as new. Keep the lineage fence, and make admission also refuse on a fence, before any receipt may expire |
| Receipt membership migration | No: new receipts already carry `HolonIds` |

So before expiry is safe: admission must consult the lineage fence, and expiry must be tied to acknowledged delivery. Audit history of usage stays in the settlement holons, not in receipts.

## CI proof

Against a CI MongoDB: commands and uncompressed `dataSize` per request (busy, quiet, and the stated mix, before and after expiry); p95 added latency; two nodes racing for the last headroom; recall instead of a false refusal; the same operation id on two nodes counted once; a skewed node clock and the 30 s margins; fence change mid-block; node killed mid-block; shutdown settles; reconciler balanced after each. Also: 1,000 settled blocks create no version records for the month bucket (AGENTS.md, "Only three databases": highly transient data is either not a holon or keeps only its current version; settlements are written once).
