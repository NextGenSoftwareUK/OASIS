# Enrolling older records and ordering delivery (hosted sync)

> **The backfill is not ready. Replication is already on in the deployed environments** (V2,
> `OASISHyperDriveConfig.AutoReplicationEnabled`, target SQLite), separately from hosted sync, which should stay off.
> "Backfill before switch-on" below therefore does not fit them; use the order under "Where replication is already on".

Updated 25 December 2026, Warp (Claude). Code: the refusal rule and queue order are OASIS#836; the backfill is draft OASIS#838 (neither merged when this was written).

## The rule

A replica takes a record it has never seen only as version 1. A later version is **refused and reported**
(`COSMIC_REPLICA_LINEAGE_CONFLICT`), because the target cannot tell a record it never had from one deleted there.
Records older than sync are copied only by the operator backfill.

## Where replication is already on

Found by reading code and settings, 25 December 2026; no database was read.

- A read or failover can return an out-of-date or partial SQLite copy as success, with no warning.
- The first edit of a record older than replication is refused and held, which stops WEB4's whole route. A new, empty
  SQLite file (another storage identity) also stops it. OASIS#836 fixes neither.

Order (each settings change and any database read needs David's yes):

1. Remove SQLite from `OASISHyperDriveConfig.AutoFailoverProviders` and `LoadBalancingProviders` (V2; keep
   MongoDBOASIS in both, or startup fails). Queuing is unaffected. This does not fully close the stale reads: saved avatar
   routing or a request can still name SQLite, so a code rule is also needed (review finding RC-18).
2. Decide whether SQLite stays a target. If not, remove it from the replication list and stop here. If so, it must be one
   file that survives deploys and that every queuing service and the worker reach. WEB4, WEB5 and WEB6 each have their
   own file today.
3. Decide the held deliveries at the front of each route (a route cannot drain past them). 535, 543 and anything behind
   them stay untouched until then.
4. Merge OASIS#836, then OASIS#839 (off by default). Fix RC-11 to RC-14 on OASIS#838.
5. With delivery paused and queuing on, dry run the backfill, confirm the ids, apply, then deliver and compare versions.
6. Only then consider letting the target serve failover again.

## Switch-on steps (only where replication is still off)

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
