# COSMIC session-held native transactions

Status 28 November 2026: main148/168; full O03 remains open. Qualified graph/key/delete source3a22c244/Corea784 passed native46178660548 (12 cases), paired46178660569 (20 compiler/15 native), XML46178662761 (18 native/2 controls), actual WEB4 builds and exact cleanup. All52 artifact entries inspected. Development edc68d6e deployed successfully as Railway959f84ce. Hosted data acceptance is separate.

## Session API and acknowledged state

Create an actor/authority-bound CosmicSession with Create; use BeginTransactionAsync(options,token), SaveChangesAsync(writeOptions,token), CommitTransactionAsync(token), RollbackTransactionAsync(token). Use await using or DisposeAsync while a transaction is held. Synchronous disposal refuses an active owner.

Held SaveChanges uses the same authorized conditional unit-of-work preparation as ordinary writes. It returns IsSaved=false until acknowledged native commit. Caller identities and accepted revisions remain private; repeated flushes use typed private after-images and prior native revisions, retaining the original publisher. Commit publishes the final acknowledged revision once and preserves edits made after the last flush. AfterSave runs after publication. Publication/callback failure after acknowledged commit must never replay a mutation.

Rollback discards private staging and preserves caller edits and original pending state. TransactionOperationIds retains identities for reconciliation. An uncertain commit freezes the session; it is never treated as acknowledged rollback.

## Qualified native reads

Registered LINQ roots and lowered native recipes rebuild at execution through the captured native owner. Queries and futures created before BeginTransaction enlist when executed. Weak registrations and bounded roots/nodes/depth avoid retaining abandoned queries. Futures must belong to their declaring session.

Qualified native3/3 paths include root rows, tracking/nontracking queries, automatic flush, Count/Any/All and selected numeric/extremum execution, projections/grouping, entity element, entity sets/joins, selected/entity-selected filtering/order/window/count/numeric/All, late set-selected composition and projected-value set rows/count/numeric. These use shipping SDK compilers/decoders, no ordinary-provider escape, replica failover or replay. Tracking resolves staged identities to original callers without accepting provisional revisions. Scalar proof capacity is distinct from final returned values; input/stage/proof admission and native result limits remain enforced.

Staged save-to-delete publishes final inactive tombstones and preserves authoritative private parents. Alternate-key lookup and holder authorization share the session gate/captured native owner. Graph reads expand through the captured SDK owner and charge every returned node and canonical payload against the cumulative transaction budget; budget refusal publishes no partial result. Rollback preserves caller values.

## New temporal and split slices under qualification

Current source b34c5e5b/Core6abf9745 is feature-only pending exact native/paired/XML gates. FindAsOf reads detached native values rather than echoing pending tracked edits. Authorization uses the current record grant. MongoDB/SQLite/Neo4j read bounded logical-version windows through their existing native archives and captured transaction owner; missing required history is an explicit error. Maximum1000 prior versions/16MiB input. Historical results remain detached. Split historical values remain refused until root and fragment versions can be aligned. Other ordinary authorities keep their existing point-version contract by capability; a held read never escapes to an ordinary owner.

Ordinary asynchronous detached split reads hydrate required actor/tenant-authorized fragments without tracking or accepting caller state. Tracking hydration preserves pending root fields. Native fragment collection is bounded at10000IDs/32MiB and chunked by the existing membership limit. Missing, duplicate or wrong-parent fragments are errors. Synchronous split entity terminals require asynchronous loading regardless of tracking mode; scalar projections stay admitted. Held split models remain refused until fragment reads/writes and publication share the held owner.

## Remaining scope and bounds

Held split models, unassigned parent references, staged reload and further lifecycle/model combinations remain open. Changing an already-staged deletion requires rollback; detaching or clearing staged entities requires finishing the transaction. Unsupported paths return explicit errors. These gaps prevent full O03 credit.

Duration defaults30seconds; default32operations,1000returned/staged rows and16MiB snapshots, configurable within CosmicNativeTransactionOptions bounds. Isolation: Mongo snapshot/majority, SQLite serializable IMMEDIATE, Neo4j explicit write transaction/read-committed. Cross-store distributed transactions and savepoints are separate capabilities.

## Qualification and API ownership

Scripts/TestHosts/qualify_cosmic_held_transaction_native.py uses isolated CI Mongo/Neo containers and disposable SQLite fixtures, shared build lease and bounded workers. It checks native session journeys, owned-write regression, kernels, WEB4 build and exact cleanup. Compact accepted receipts live in Docs/WIP/COSMIC ORM; no shared Atlas tests.

SQL/AI engines are backend-owned at POST /api/data/query-cql/sql and /api/data/query-cql/ask. Browsers call those endpoints; Web4Site cql-text.js/cql-ask.js must not acquire a second query engine. Changes to query semantics belong in the backend.
