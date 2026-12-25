# Replica enrolment and queue ordering (Warp (Claude), 25 December 2026)

Required before hosted sync is switched on. Fix in draft OASIS#836 (not yet verified on the engines).

## Records that existed before replication

Nothing enrolled them: the initial baseline runs only from the manual repair command on a held obligation and from the
verified migration. A record's next write reached the replica at version 2 or later with no predecessor, was held as
`COSMIC_REPLICA_LINEAGE_CONFLICT` and stopped that target's queue.

OASIS#836 makes the MongoDB, SQLite and Neo4j receivers copy such a record whole when their store has no live record,
replica head, history or write receipt for it. Anything else is still a conflict that stops and is reported.

Still required:

1. A backfill that copies records which are never written again. Without it a replica is incomplete.
2. The same rule, with that engine's own history check, in the DynamoDB, Firestore, Supabase, IPFS, Oracle and
   SQL Server receivers, which still require version 1.
3. Neo4j's history check reads up to 10000 write receipts and refuses beyond that. It needs an indexed record list.

Obligations already held stay held. Nothing is replayed, including 535 and 543.

## Ordering: per record, not per target (design, not built)

Lineage needs the writes of one record in order. Unrelated records need no order between them, except where one
obligation carries several records. Today `ClaimNextAsync` takes the oldest unfinished row for a target, so one held
record stops everything behind it.

Smallest safe change, in the MongoDB, SQLite and Neo4j outboxes:

1. Store `RecordIds` (every record the obligation carries) on the row when it is enqueued.
2. Claim the oldest due row whose `RecordIds` share nothing with any earlier unfinished row of that target, whatever
   that row's state (pending, leased, waiting to retry or held).
3. A row without `RecordIds` (written before this) blocks everything behind it, as now.
4. Held rows stay held, and status and health keep reporting them, since the queue moving no longer shows them.

Tests: a held record, a later write of the same record (must wait) and of another record (must be delivered), and an
obligation sharing one record with a held one (must wait), on all three engines.
