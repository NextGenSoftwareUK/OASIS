# Replica enrolment and queue ordering (Warp (Claude), 25 December 2026)

Required before hosted sync is switched on. Written in draft OASIS#836; **not yet verified on the engines**, and nothing
was built locally.

## Records that existed before replication

A record's next write reached the replica at version 2 or later with no predecessor, was held as
`COSMIC_REPLICA_LINEAGE_CONFLICT` and stopped that target's queue.

All nine receivers now copy such a record whole when their store has no live record, replica head, history or write
receipt for it. Anything else, including a hard delete of a record never seen, is still a conflict that stops and is
reported.

## Records never written again

`--cosmic-backfill-replica <request.json>` (MongoDB source; Neo4j or SQLite target) counts them (`Apply` false) or copies
them. It is run by an operator only, reads one page of at most 1000 records, paces itself at `RecordsPerSecond` (1 to 50),
resumes from the `After` cursor it printed, and leaves records written at or after `WrittenBeforeUtc` to their own
obligations.

Request fields: `OperatorId`, `SourceStoreIdentity`, `TargetProvider`, `TargetStoreIdentity`, `WrittenBeforeUtc`,
`Apply`, `Limit`, `RecordsPerSecond`, `After`.

## Ordering: per record

The MongoDB, SQLite and Neo4j outboxes claim the oldest due obligation that shares no record with an earlier unfinished
one. A held head no longer stops the route; the route stays degraded and reports it. A held obligation that cannot be read
still blocks everything behind it. One claim looks past at most 200 unfinished obligations.

## Still open

- Engine tests for the six other receivers (DynamoDB, Firestore, Supabase, IPFS, Oracle, SQL Server).
- A Supabase store needs `oasis_replica_record_written` from `supabase-replication-schema.sql` applied.
- History checks that scan receipts refuse beyond a bound: 10000 on Neo4j and Firestore, 100 scan pages on DynamoDB.
- The backfill reports, and does not copy, records with no committed source revision (never written through a
  conditional write).

Obligations already held stay held. Nothing is replayed, including 535 and 543.

## Review of 25 December (OASISDocs Security/Review-PR836-Unseen-Replica-Records-2026-12-25.md)

- "Removed here" means a removal the store can still show: a write receipt or archived version. **An ordinary hard delete
  leaves neither, so such a record is currently copied back (RC-1). Not fixed.** The search limits on Neo4j and DynamoDB
  also count the replica's own receipts (RC-4). Not fixed. Proposed for both: a marker keyed by record id, written by every
  physical delete.
- The backfill command runs only where `OASIS_SANDBOX` is `true`.
- RC-6 (backfill does not check for waiting entries) and RC-7 (re-arm only at the front of a route) are open.
