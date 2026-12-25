# Enrolling older records and ordering delivery (hosted sync)

> **The backfill is not ready, and hosted sync must stay off.** It is draft OASIS#838, with review findings RC-11 to
> RC-16 open, and it refuses `Apply` everywhere. The switch-on steps below cannot be carried out yet. OASIS#836 holds only
> the refusal rule and per-record ordering.

Updated 25 December 2026, Warp (Claude). Code: the refusal rule and queue order are OASIS#836; the backfill is draft OASIS#838 (neither merged when this was written).

## The rule

A replica takes a record it has never seen only as version 1. A later version is **refused and reported**
(`COSMIC_REPLICA_LINEAGE_CONFLICT`), because the target cannot tell a record it never had from one deleted there.
Records older than sync are copied only by the operator backfill.

## Switch-on steps

1. **Dry run** the backfill (`--cosmic-backfill-replica`, `Apply: false`) page by page until `Finished`. It copies nothing.
   It counts and lists, in `MissingIds`, the records the target does not have.
2. **Confirm.** Any listed record may have been deleted on the target. Check them, and keep only the ids to copy.
3. **Backfill** with `Apply: true` and those ids in `ConfirmedIds`, using the same `After` and `Limit` as the dry run page.
4. **Check nothing is refused:** `Failed` is empty and no delivery for the target is held with
   `COSMIC_REPLICA_LINEAGE_CONFLICT`.
5. **Switch sync on** for that target. Records created from then on copy from version 1.

## A record refused after switch-on

The held delivery shows the reason in its last error. It holds back only that record's later changes. Run the dry run,
confirm the id, and backfill it: the current version is copied and the held deliveries that version already contains are
completed (recorded as `SupersededByEnrolment` with the operator id), so later changes carry on. A delivery that names
several records is left held.

## Limits

- **Not ready for hosted sync:** DynamoDB, Firestore, Supabase, IPFS, Oracle and SQL Server. They have no first-copy
  capability (the backfill refuses them), no engine tests of this, and their queues still order per target, so one refused
  record stops the route.
- The backfill reads MongoDB, writes Neo4j or SQLite, and runs only where `OASIS_SANDBOX` is `true`. A production
  switch-on needs that restriction reviewed first.
- A target that removed a record itself with a conditional write still refuses it at backfill. An ordinary hard delete
  leaves nothing to find, so only the check in step 2 protects against bringing it back.
- The held-route view stays degraded while a held delivery is at the front, and re-arming works per record.
- **Per-record ordering has no effect on WEB4 yet (RC-17).** WEB4 runs HolonReplicationDeliveryHostedService, which
  skips a whole route while its first entry is held. Fixing it releases waiting deliveries, so it needs its own pull
  request, a list of what waits on each route first, and David's yes for anything on the routes of 535 and 543.
