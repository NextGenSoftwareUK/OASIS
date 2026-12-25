# HyperDrive two-way replication: design

Agreed 25 December 2026. Replication set: MongoDB, Neo4j and SQLite. A save on any of them reaches the others.

## Rules

1. **Every change queues with the write.** Owned saves, plain saves, clans, file uploads and deletes commit their
   delivery rows in the same transaction as the data.
2. **Destination approvals are written at startup**, so a save during an outage can still queue.
3. **One held record holds only itself**, in every delivery worker.
4. **Outage rule.** Each target keeps a caught-up mark, written by its delivery worker with the ids of held records.
   - **When the outage began** is the first failed contact with the main store, stored in the copy so a restart keeps
     it. The copy was caught up only if its last complete confirmation was under 60 seconds old then; a missing or
     future time means it was not. A copy that was not serves a record only to its creator.
   - A caught-up copy keeps serving for the whole outage, and changes made on it take effect there at once.
   - **Allowed list.** A copy refuses everything except: reading a holon, saving or deleting a holon, removing access,
     ending a session, renewing a session and (stage 2) signing in. The managers enforce it, for every API.
   - Until stage 2 a copy answers nothing about avatars, sessions or sign-in.
   - **Removals** (access, sessions, accounts, deletes, privacy, password change or reset, two-factor change, API key or
     consent revoked, role or group membership removed): the service making it writes a refusal to the shared store,
     or to the copy where there is none, then commits to the main store, then clears the refusal once the copy has the
     change. If the commit fails the refusal is withdrawn. If the refusal cannot be written, the reply says the removal
     is not yet in force and names the copy. Every service checks the refusals before serving a copy.
   - **Sessions.** A session renewed on a copy keeps its original end time and each credential renews once. The trusted
     time without a fresh confirmation is a typed DNA setting, defaulting to that end time. New sign-in needs a
     caught-up copy, no reduced mode and no waiting refusal. Registration is refused.
   - **Reduced mode** applies to any service without MongoDB and without a shared store: public records are served,
     records shared with the person (including group records) are refused, as are other people's private records, and
     lists apply the same rule to each result and say they are incomplete.
   - **On return**, a change made on a copy is applied only if the actor has access on the main store now; otherwise it
     is held as a conflict.
   - A held or waiting record is never served from the copy. Serving from a copy stays off until every writer queues.
   - **When the main store returns**, a service sends its waiting changes, removals first, before it reads those records
     from the main store again. Until a record's change has arrived, that record is refused or served from the copy. A
     removal is never lost to a conflict: if it cannot be applied as saved, the refusal is written to the main store and
     stays until an operator decides.
   - On a copy, a save may not widen access: it may not add a grant, make a record public or change its owner. System
     records (wallets, credits, usage, claims and similar) are refused.
   - If it is not known whether the main store committed a removal, the refusal stays until that is known. On return, a
     change is applied only if the actor has access now, their account is active, and the session that made the change
     has not since been ended.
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
| Two services saving the same record | each on its own file, a conflict when MongoDB returns | detected at save when both have lost MongoDB, otherwise when it returns |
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
- A retired file that comes back is filled again before it is marked complete.

## Refill (stage 1)

A copy of a main store that already holds records counts only after it has been filled: its row is first committed as
filling with a run id, any unqueued write clears it, and it is marked filled only if that run id is unchanged. Records
found only on the copy are listed and copied back as a separate confirmed step. Off by default and rate limited. It
covers per-host files; server stores still need their own.

## Accounts (stage 2)

Switched on by `OASIS.OASISHyperDriveConfig.ReplicateAccountsDurably` (default `false`) together with HyperDrive V2.
While it is off nothing is queued and accounts behave as before. MongoDB and SQLite only.

Each store keeps a queue of which account record changed; a queued row holds a record id and flags, never a password,
token or key. The record itself is read from its store when it is delivered, so nothing is stored a second time.
Only private stores (`IPrivateAccountStore`) can take part.

| Action while the main store is down | What happens | Why |
| --- | --- | --- |
| Sign up | Not created on the main store afterwards. An account created on a copy stays on the copy and its row is held. | A copy cannot know that the name or email is free. |
| Sign in | The serving rules are unchanged. A session issued on a copy is added to the main record when it returns, unless the account or its sessions were ended there in the meantime. | A new session changes nothing else. |
| Password, email or other account change | Kept on the copy and held for a person to decide. The main store is not overwritten. | A copy may be out of date. |
| Session revoke, sign out everywhere | Merged into the main record. A revoked session stays revoked in every store. | Removals must reach every store. |
| Delete or deactivate | Waits for the main store. Removals made on the main store reach the copies, including copies holding an unsettled change. | Risky actions wait; removals must reach the copy. |

Main to copy delivery writes the main record to the copy. A copy that holds an unsettled change receives only the
removals, and its row is held. Records are delivered copies first, then main.

Limits: changes made before the worker's first pass after a start are not queued; on SQLite a change only to a child
table of an avatar detail may not queue; MongoDB partial profile patches are not queued; a MongoDB save that races the
clearing of its row can report a save conflict; Neo4j is not covered; a held row has no command to settle it yet.
