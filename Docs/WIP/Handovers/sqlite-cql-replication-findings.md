# SQLite CQL replication check: findings (2026-11-23)

Pushed to OASIS Development:
- 61b1d01d5e0: SQLite activation repairs duplicate Avatar Username/Email from before the unique indexes existed. Later duplicates get "<value>#legacy-<AvatarId>"; the originals are kept in the CosmicAvatarIdentityRepair table. Covered by a unit test (passes locally).
- 61b1d01d5e0: data/load-holon now returns OASIS_RECORD_NOT_FOUND (HTTP 404) for a missing holon. Before, it returned the generic "The provider returned no holon read result."
- 15798b127af: Verify-HostedCqlDemo.py takes --environment production / --base.

Root cause on production (and dev): no replicas are delivered at all. Neo4j also misses every probe holon, not just SQLite.
- Railway WEB4 has OASIS_PAUSE_HYPERDRIVE_WORKERS=true on dev and production. It was set during the 2026-11-18 shared-Mongo stand-down (Docs/WIP/HyperDrive-Providers/SHARED_MONGO_STANDDOWN_2026-11-18.md).
- That flag stops HolonReplicationDeliveryHostedService from registering, so outbox replicas never reach SQLite or Neo4j.
- The replication config in OASIS_DNA_JSON is the same on both environments. It is not the cause.
- Turning the workers back on restarts background loops against shared Atlas. David must decide this. Nothing has been changed.

Probe: three manual saves on prod and two on dev, from free sandbox sessions (a holon named "probe").
Temporary worktree: C:/Source/OASIS2-sqlitefix (detached). Remove it when the work is done.

## 2026-11-23: stuck SQLite replication lanes (read-only investigation)

Workers were unpaused on dev and production. Neo4j now receives copies. SQLite receives none. Evidence comes from the CosmicHolonOutbox collection in OASISAPI_DEV and OASISAPI_LIVE.

### Dev
- The current SQLite route is hyperdrive-target-v2:SQLLiteDBOASIS:...2461 (since 2026-11-18). Its head, seq 890, is ReconciliationRequired with COSMIC_REPLICA_AUTHORIZATION_DENIED. 11 entries wait behind it, including today's demo saves.
- Cause: seq 890 (and 891, the next version of the same holon) is PIPER_GAME_PROGRESS holon 8a5b0867. CreatedByAvatarId is 7c6eed0e; it was saved by actor 22e86ca9.
  - HolonManager's owned save authorizes non-creators through shared access (ResolveAccessAsync in AuthorizeOwnedPlanAsync) and always enrolls replication.
  - CommittedOwnerReplicationPolicy requires every node's CreatedByAvatarId to equal the actor.
  - So a committed, authorized shared edit can never be delivered, and the lane blocks permanently. The dispatcher puts AUTHORIZATION_DENIED in its reconcile list.
- Superseded lanes, which get no new writes:
  - v1 hyperdrive-target:SQLLiteDBOASIS, held at 535 (LINEAGE_CONFLICT).
  - v1 Neo4j to SQLite, held at 14.
  - Old v2 ...4982, held at 543: AUTH_DENIED with the same PIPER pattern (PIPER_SESSION_REPORT).
- No supported tool releases an AUTH_DENIED head. --cosmic-repair-baseline accepts only a lineage-conflict head.

### Production (master 276bb6e)
- The v2 SQLite route ...AB2C2 is held at seq 2: COSMIC_REPLICA_STORAGE_BINDING_INVALID, attempted once at 07:13 after the unpause. 9 entries wait behind it.
- /data/OASISSQLLiteDB.db has a valid CosmicReplicationStoreIdentity row and passes its integrity check. An extra /app/OASISSQLLiteDB.db ships in the image (tracked file ONODE/.../WebAPI/OASISSQLLiteDB.db, csproj Content). It has no identity table and is unmodified since the build (02:35).
- The exact exception is not logged: SqliteStorageIdentity.Read failures are folded into _INVALID with no detail. Root cause not yet proven. Leading hypothesis: something read the /app file, or the read hit a passing SQLite error during the redeploy, and it was classified as terminal.
