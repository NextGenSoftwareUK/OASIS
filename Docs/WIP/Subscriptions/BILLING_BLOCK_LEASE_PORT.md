# Block leases on the main billing line (BILL-1): design for review

28 December 2026, billing builder. For the Tech Lead and reviewer before anything is wired into the request path.
The reviewed lease design of 23 December is `BILLING_BLOCK_LEASE_DESIGN.md` on `claude/billing-block-leases`.

## Why the old branch is not merged

It and the main line carry two separate holon ledger ports (61 commits apart, add/add conflicts on the whole Ledger
folder). Only the lease parts are ported: `Leases/`, lease entries on the month bucket, block settlement, the reconciler
change, the database clock capability in Core, the DNA switch (`OASIS.BillingBlockLeases.Enabled`, off) and the tests.

## What changed since that design

The main line now saves every request in the holon usage outbox (`Web4UsageExecution`: begin, observed outcome, enqueue,
acknowledge) before the ledger is touched. A lease that only replaces the ledger writes still writes the outbox on every
request, so it cannot reach the target of under 10 commands per billed request.

## Proposal

- Authority answers an admission with `Leased = true` when it was counted from a block.
- For a leased operation the execution handle writes no outbox record: start, outcome and settlement are in memory, and
  the reply goes out without a save. The block settlement is the durable record.
- Only plain counted requests are leased (one `api.request` unit, no money, grant, app or provider measurement). Everything
  else keeps the outbox and per-operation record, so settle after reply is unchanged for money.

## What this gives up, for review

1. A crash loses the unsettled block: those requests are free (at most one block per account per node). Accepted on 23
   December for the ledger; with no outbox there is also no per-request trace of them.
2. The idempotency key of a leased request is remembered in memory (30 minutes) and in the block settlement. After a
   restart, a retry of an unsettled request runs again and is counted once.
3. A retry on another node before either block settles runs twice and is counted once.

If 2 or 3 is not acceptable for some routes, those routes stay per operation (decided by the endpoint policy).

## Still open

Wiring, store failover for the lease writes (same ledger path as other billing), outage charges, and the CI size and
growth measurement (documents and bytes per charge, current against blocks, over a year at a stated rate).
