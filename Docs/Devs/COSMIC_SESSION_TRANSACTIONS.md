# COSMIC session-held native transactions

Status28November2026: qualifieddf6eec93/Corec6bf8c48 passed native46171225889(12cases) and paired46171049588(20compiler/15native),32artifact entries inspected, actual WEB4 build and exact cleanup. Development e3f949b3 deployed successfully as Railway08ea4dff. Hosted data acceptance is separate. Main148/168; full O03 remains open.

## Session API and acknowledged state

Create an actor/authority-bound CosmicSession with its existing Create method; use BeginTransactionAsync(options,token), SaveChangesAsync(writeOptions,token), CommitTransactionAsync(token), RollbackTransactionAsync(token). Use await using or DisposeAsync while a transaction is held. Synchronous disposal refuses an active owner.

Held SaveChanges uses the same authorized conditional unit-of-work preparation as ordinary writes. It returns IsSaved=false until acknowledged native commit. Caller-generated identities and accepted revisions remain private; repeated flushes use typed private after-images and prior native revisions, while retaining the original caller publisher. Commit publishes the final acknowledged revision once and preserves edits made after the last flush. AfterSave runs after publication. Publication/callback failure after acknowledged commit must never replay a mutation.

Rollback discards private staging and preserves caller edits and original pending state. TransactionOperationIds retains identities for reconciliation. An uncertain commit freezes the session; it is never treated as acknowledged rollback.

## Qualified read breadth

Registered LINQ roots and lowered native recipes are rebuilt at execution through the captured native owner. Queries and futures created before BeginTransaction therefore enlist when executed. Weak registrations and bounded roots/nodes/depth avoid retaining abandoned queries. Futures must belong to their declaring session.

Qualified native3/3 paths include root rows, tracking/nontracking queries, automatic flush, scalar Count/Any/All and representative selected numeric/extremum execution, basic projection/grouping, entity element, entity sets and joins, entity composition/count, and entity/set selection/count. These use shipping provider SDK compilers/decoders, no ordinary-provider escape, replica failover or automatic replay. Tracking reads resolve staged identities to original callers without accepting provisional revisions. Scalar proof capacity is distinct from the final returned value; input/stage/proof admission and native transaction result limits remain enforced.

## Further qualified native reads

Exact0160219f/Corec6 passed46173446320(native12) and46173446318(20compiler/15native),32artifact entries/WEB4/exactcleanup. Selected/entity-selected filtering/order/window rows and count/numeric/All, late set-selected composition and projected-value set rows/count/numeric are verified3/3. Published Development238e10c9; deployment pending. Mongo value sets use one transaction-compatible lookup compiler shared by ordinary and held execution.

## Implemented slices awaiting qualification

Exact20689ec3/Core403b144c adds staged save-to-delete and alternate-key owner reads. Native46175806057/paired46175806022 are the combined-source gates;37proof groups/50timings,3cleanup IDs/4committed native operations per store. Private continuation retains an assigned native parent while the caller parent remains unspecified. Soft deletion is verified as a tombstone, not physical removal. Key lookup and authorized holder read share the session gate and captured SDK owner; journeys cover own provisional key, foreign private holder and ordinary committed key.

These are source implementations pending qualification. They are excluded from Development238e10c9. Changing an already-staged deletion still requires rollback. FullO03 remains open.

## Remaining scope

Temporal versions, alternate-key reads, specialized graph expansion, split-model hydration, unassigned parent references, staged reload and further held lifecycle/model cases remain open. Changing an already-staged deletion remains refused; detaching or clearing staged entities requires finishing the transaction. Unsupported paths return explicit errors. These gaps prevent full O03 credit.

Duration defaults30seconds; default32operations,1000returned/staged rows and16MiB snapshots, configurable within CosmicNativeTransactionOptions bounds. Isolation: Mongo snapshot/majority, SQLite serializable IMMEDIATE, Neo4j explicit write transaction/read-committed. Cross-store distributed transactions and savepoints are separate capabilities.

## Qualification and API ownership

Scripts/TestHosts/qualify_cosmic_held_transaction_native.py uses isolated CI Mongo/Neo containers and disposable SQLite fixtures, the shared build lease and bounded workers. It checks native session journeys, owned-write regression, kernels, actual WEB4 build and exact owned cleanup. Compact accepted receipts live in Docs/WIP/COSMIC ORM; no shared Atlas tests.

These are Core C# library capabilities. SQL/AI engines are backend-owned at POST /api/data/query-cql/sql and /api/data/query-cql/ask. Browsers call those endpoints; cql-text.js/cql-ask.js are not separate engines to upgrade.


Accepted update: exact2fc232e2/Core403b144c passed native46175317831 andpaired46175056773,32artifact entries/WEB4/exactcleanup. Provisional alternate-key lookup, foreign private-holder isolation and staged save-to-delete with authoritative parent preservation are verified on all3stores. Not deployed yet. The newer37group ordinary-key/peer-combined journey remains subject to exact20689ec3 gates; fullO03open.
