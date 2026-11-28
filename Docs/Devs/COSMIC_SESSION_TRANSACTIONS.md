# COSMIC session-held native transactions

Status: feature-branch row workflow passed native12case46165420317 on897371cd/Core380b6bf0; paired46165420285 passed20compiler/15native on the same source;32artifact entries inspected. Hosted acceptance remains separate. Held full-scalar extension qualification pending as of28November2026. Full O03 parity remains open. MongoDB, SQLite and Neo4j use their shipping provider SDK owners; no replica failover, ordinary-provider escape or automatic replay is allowed inside the held transaction.

## C# session API

Create an actor/authority-bound CosmicSession through its existing Create method, then use BeginTransactionAsync(options, token), SaveChangesAsync(writeOptions, token), CommitTransactionAsync(token) or RollbackTransactionAsync(token). Use await using / DisposeAsync while a transaction is held; synchronous Dispose refuses an active native owner.

SaveChanges prepares the same authorized conditional unit of work as an ordinary session. Within a held transaction its result has IsSaved=false: generated caller identities and accepted revisions remain unpublished. Later flushes use private native after-images and native revisions, retaining the original caller publication owner. Commit returns IsSaved only for an acknowledged native commit. It publishes the final staged revision once and preserves edits made after the last flush. AfterSave runs only after that publication. An acknowledged commit followed by a callback/publication failure must never be replayed as a mutation.

Rollback discards private staging, preserves caller edits and the original pending Added/Modified/Deleted state, and does not accept provisional provider revisions. TransactionOperationIds retains the operation identities for reconciliation. An uncertain commit freezes further session use; it is never treated as an acknowledged rollback.

## Reads and automatic flush

Actor, model, tenant, filter and result limits remain bound to their admitted queries. Registered LINQ roots and any lowered typed-set recipes are rebuilt bottom-up through the selected native provider at execution. Pre-created queries and futures therefore cannot retain an ordinary provider when executed inside the held owner. Abandoned query registrations use weak keys; each execution has bounded roots, nodes and depth. Futures must belong to their declaring session.

A tracking read of a staged identity resolves to the existing caller object without globally accepting its provisional revision. No-tracking reads return native provisional values as temporary results. Automatic flush compares the caller against its last private submission, so an unchanged staged Add does not flush repeatedly. Notification acceptance preserves edits made after the final submission.

## Current scope and explicit refusals

The initial public journey covers bounded root row queries, deferred LINQ/futures, authorized root writes, repeated save flushes, commit, rollback and lifecycle callbacks on all three native owners, subject to qualification. Maximum duration is30seconds; defaults are32operations,1000returned/staged rows and16MiB snapshots, with explicit bounded configuration available in CosmicNativeTransactionOptions.

Held Count/LongCount/Any/All and selected Min/Max/Sum/Average now share their ordinary native compiler/decoder on the held SDK owner; this full-scalar increment awaits qualification. Mongo numeric/checked/extremum helpers propagate the captured session and remaining server deadline. Basic projection/grouping and entity element execution now have held owner enrollment, with representative qualification pending. Entity set/join read enrollment is also implemented with qualification pending; additional composed read contracts remain open. Mongo entity sets use one shared transaction-compatible lookup compiler because MongoDB forbids unionWith in transactions. Temporal versions, alternate-key reads and split-model hydration are explicitly refused while held. Repeated deletion, changing an already staged save into deletion, references to unassigned parents, reload of staged entities and detaching/clearing staged entities also remain unenrolled. Unsupported capability never falls back to an ordinary read. These gaps prevent full O03 credit.

Native isolation is provider-specific: Mongo snapshot/majority, SQLite serializable IMMEDIATE, and Neo4j explicit write transaction/read-committed. This is not a cross-store distributed transaction, savepoint implementation or promise of identical isolation semantics.

## Qualification and related surfaces

The dedicated CI runner is Scripts/TestHosts/qualify_cosmic_held_transaction_native.py. It uses isolated Mongo and Neo4j containers plus disposable SQLite data, the shared build lease and bounded .NET workers. It verifies the public session journey, existing owned-write regression, held kernels, actual WEB4 compilation and exact owned cleanup. Accepted receipts and remaining coverage belong in Docs/WIP/COSMIC ORM.

This is a Core C# library change, not a new network endpoint. SQL and AI Search/Ask engines remain backend-owned at WEB4 /api/data/query-cql/sql and /ask; no browser engine copy is changed.


Entity composition/count and entity/set selection/count now also retain the held owner; this further slice awaits native qualification. Selected-result composition and other advanced contracts remain explicitly unenrolled until implemented.
