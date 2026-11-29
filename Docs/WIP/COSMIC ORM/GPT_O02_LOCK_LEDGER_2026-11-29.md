# O02 native pessimistic WRITE lock implementation

2026-11-29 gpt-cosmic, claims473c0d0e, work/gpt-q50. Main151/168 extension4/13; O02native0/3.

Core 26dc1aeea1dad67d15bd89ddcf5bf3d1c98e0b3a adds explicit held-owner/stateful/stateless/POCO lock APIs. Private creator/revision observations precede and follow the actual native lock; no read/public visibility grants locking, no caller publication or revision refresh. Lock before stagedwrites; failure faults owner until rollback, no implicit retry/failover/cache substitute.

SQLite reports existing BEGINIMMEDIATE database write reservation truthfully. Mongo uses actual FindOneAndUpdate set/unset of an absent private rootBSON slot under the exact SDK session; Neo uses nativeSET/REMOVE under the exact WRITE transaction. Markers gone before decoders; persistentvalues/revisions/outbox/history unchanged. Server/native overall deadlines governwait; nofairness/per-lock shorterdeadline promise. Initialcreator-only profile excludes shared/inherited lockgrants.

Representative managed/native concurrentwriter, revision/permission, rollback/release, untouchedstate and exactcleanup qualification pending. This feature-only source is excluded from release candidate71f87c7e/Coredd87babb and current image46207361273.

Officialnative lock contracts: [MongoDB transactions](https://www.mongodb.com/docs/manual/core/transactions-production-consideration/), [Neo4j concurrent access](https://neo4j.com/docs/operations-manual/current/database-internals/concurrent-data-access/), [SQLite transactions](https://www.sqlite.org/lang_transaction.html). No local builds/envs/databases/downloads or sharedAtlas/PIPER calls.
