# HyperDrive two-way replication: design

Agreed 25 December 2026. Replication set: MongoDB, Neo4j and SQLite. A save on any of them reaches the others.

## Rules

1. **Every change queues with the write.** Owned saves, plain saves, clans, file uploads and deletes commit their
   delivery rows in the same transaction as the data.
2. **Destination approvals are written at startup**, so a save during an outage can still queue.
3. **One held record holds only itself**, in every delivery worker.
4. **Outage rule.** Each target keeps a caught-up mark, written by its delivery worker with the ids of held records.
   - A copy that was caught up when the outage began keeps serving for the whole outage, and changes made on it take
     effect there at once.
   - While both stores are up, a removal (access taken away, session ended, account disabled, record made private or
     deleted) is confirmed only once the copy has it, or the reply says it is pending. A pending removal is kept
     durably and that record or session is refused on the copy.
   - Where this copy cannot see other services' changes (a file per service, no shared store), the service reports
     reduced mode: signed-in people keep their own records; other people's private records are refused.
   - Always refused from a copy during an outage: reading or exporting keys, sending or minting, payments, changing
     a password or email address, granting access, and admin actions.
   - How long a session is trusted without a fresh confirmation is a typed DNA setting; the default is the session's
     own expiry.
   - A held or waiting record is never served from the copy. Serving from a copy stays off until every writer queues.
5. **Shared second store.** Each service has its own SQLite file, so during an outage anything another service could
   have changed is served from Neo4j in preference.
6. **Conflicts are reported, never overwritten.** Two saves of the same record during an outage are a conflict for an
   operator to resolve.
7. **A store that has lost its data** is recognised and refilled before it counts as caught up.

**Destinations.** Approvals are kept per destination store, not per provider type, and a delivery worker takes only
the routes for its own store. This comes before a second worker runs.

## Stages (each tested and releasable)

| Stage | Content | State |
|---|---|---|
| 1 | Holons: every path queues, startup approvals, per-record ordering, caught-up mark, two-way on WEB4 | open |
| 2 | Avatars: durable queue for sign-in and account changes | open |
| 3 | WEB5 to WEB10: a worker per store, refill of an empty file. Correct without permanent disks | open |
| 4 | Operator tool to list and resolve conflicts | open |

## Proof

One outage test on GitHub with real MongoDB, Neo4j and SQLite: stop MongoDB mid-run; saves, sign-in and deletes
carry on; bring it back; compare all stores as equal. It runs from the start and fails until each stage passes.

## Depends on

- The deployed Neo4j services were stopped on 26 November 2026 to save cost (data volumes kept). Stage 1 needs one
  running before Neo4j can take part in production.
- Delivery workers must not be paused (`OASIS_PAUSE_HYPERDRIVE_WORKERS`).

## Without a shared second store

Stage 1 must be correct with MongoDB and WEB4's SQLite only; a shared second store is preferred when configured.

| During a MongoDB outage | MongoDB + one service's SQLite | With a shared second store |
|---|---|---|
| Records that service wrote, or received while caught up | safe to read, save and delete | safe |
| Records another service saved after the last delivery | not visible; the copy can be out of date | visible |
| Permission changes made by another service inside the window | not visible to this one | visible |
| Two services saving the same record | each on its own file, a conflict when MongoDB returns | detected at save |
| A service that restarts without a disk | copy and queued saves lost | survives |

**Cheaper shared stores.** Any store with atomic binding, a transaction-bound outbox and a committed receiver
qualifies; today that is MongoDB, SQLite and Neo4j. A second MongoDB (small single-node replica set on a disk) needs
no new provider code and no graph database, but still costs a service and a disk. A SQLite file cannot be shared
safely between services. A PostgreSQL store would need those three capabilities written first. Prices are not
checked here.

## Returning and onward changes

- A change made on a copy to a record first saved on the main store is accepted there when its previous version and
  version number match what the main store holds, and the main store takes over the lineage in the same transaction.
- A change a store receives is queued onward to every other destination except where it came from, in the same
  transaction, keeping its operation id.
- Only a running delivery worker registers a destination file; one not seen for a set time is retired. A new file is
  not complete until it has been filled.
