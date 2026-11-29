# COSMIC session-held native transactions

Status 28 November 2026: main149/168; O03 spanning-call transaction breadth is verified natively3/3. Source97608349/Core332e25db passed native46192152732 (12 cases;90 session groups per store), paired46192152733 (20 compiler/15 native), XML46192153360 (18 native/2 controls), actual WEB4 builds and exact cleanup. All52 artifact entries inspected. Prior plain-class source6833e861/Core5261dd39 deployed as Development93bed6e6, Railway2740443d SUCCESS. Final O03 source d6ea1606/Core7e7b82a6 passed all three gates and was published as Development790cce15 at22:02:08UTC; exact deployment is pending. Hosted data acceptance is separate.

## Session API and acknowledged state

Create an actor/authority-bound CosmicSession with Create; use BeginTransactionAsync(options,token), SaveChangesAsync(writeOptions,token), CommitTransactionAsync(token), RollbackTransactionAsync(token). Use await using or DisposeAsync while a transaction is held. Synchronous disposal refuses an active owner.

Held SaveChanges uses the same authorized conditional unit-of-work preparation as ordinary writes. It returns IsSaved=false until acknowledged native commit. Caller identities and accepted revisions remain private; repeated flushes use typed private after-images and prior native revisions, retaining the original publisher. Commit publishes the final acknowledged revision once and preserves edits made after the last flush. AfterSave runs after publication. Publication/callback failure after acknowledged commit must never replay a mutation.

Rollback discards private staging and preserves caller edits and original pending state. TransactionOperationIds retains identities for reconciliation. An uncertain commit freezes the session; it is never treated as acknowledged rollback.

## Qualified native reads

Registered LINQ roots and lowered native recipes rebuild at execution through the captured native owner. Queries and futures created before BeginTransaction enlist when executed. Weak registrations and bounded roots/nodes/depth avoid retaining abandoned queries. Futures must belong to their declaring session.

Qualified native3/3 paths include root rows, tracking/nontracking queries, automatic flush, Count/Any/All and selected numeric/extremum execution, projections/grouping, entity element, entity sets/joins, selected/entity-selected filtering/order/window/count/numeric/All, late set-selected composition and projected-value set rows/count/numeric. These use shipping SDK compilers/decoders, no ordinary-provider escape, replica failover or replay. Tracking resolves staged identities to original callers without accepting provisional revisions. Scalar proof capacity is distinct from final returned values; input/stage/proof admission and native result limits remain enforced.

Staged save-to-delete publishes final inactive tombstones and preserves authoritative private parents. Alternate-key lookup and holder authorization share the session gate/captured native owner. Graph reads expand through the captured SDK owner and charge every returned node and canonical payload against the cumulative transaction budget; budget refusal publishes no partial result. Rollback preserves caller values.

## Qualified temporal and split slices

FindAsOf reads detached native values rather than echoing pending tracked edits. Authorization uses the current record grant. MongoDB/SQLite/Neo4j read bounded logical-version windows through their existing native archives and captured transaction owner; missing required history is an explicit error. Maximum1000 prior versions/16MiB input. Historical results remain detached. Split historical values remain refused until root and fragment versions can be aligned. Other ordinary authorities keep their existing point-version contract by capability; a held read never escapes to an ordinary owner.

Ordinary asynchronous detached split reads hydrate required actor/tenant-authorized fragments without tracking or accepting caller state. Tracking hydration preserves pending root fields. Native fragment collection is bounded at10000IDs/32MiB and chunked by the existing membership limit. Missing, duplicate or wrong-parent fragments are errors. Synchronous split entity terminals require asynchronous loading regardless of tracking mode; scalar projections stay admitted. Held split reads and staged writes now share the captured native owner and cumulative budget. Required fragments reauthorize current grants on every hydration, including previously tracked fragments. Missing/foreign fragments cannot be supplied from a stale identity map. Generated parent references bind to private IDs before authorization; same-plan and previous-flush references are supported, with explicit ID conflicts and mixed cycles rejected. Caller IDs remain unpublished until commit.

## Remaining scope and bounds

Temporal split-version alignment and further lifecycle/model combinations remain open. Explicit database-value and reload operations never auto-flush edits; staged reload preserves private identity/revision and the last submitted parent references, discarding only unstaged business edits. Changing an already-staged deletion requires rollback; detaching or clearing staged entities requires finishing the transaction. Unsupported paths return explicit errors. These restrictions remain explicit cross-feature limitations; they do not remove the verified spanning-call transaction capability.

Duration defaults30seconds; default32operations,1000returned/staged rows and16MiB snapshots, configurable within CosmicNativeTransactionOptions bounds. Isolation: Mongo snapshot/majority, SQLite serializable IMMEDIATE, Neo4j explicit write transaction/read-committed. Cross-store distributed transactions and savepoints are separate capabilities.

## Qualification and API ownership

Scripts/TestHosts/qualify_cosmic_held_transaction_native.py uses isolated CI Mongo/Neo containers and disposable SQLite fixtures, shared build lease and bounded workers. It checks native session journeys, owned-write regression, kernels, WEB4 build and exact cleanup. Compact accepted receipts live in Docs/WIP/COSMIC ORM; no shared Atlas tests.

SQL/AI engines are backend-owned at POST /api/data/query-cql/sql and /api/data/query-cql/ask. Browsers call those endpoints; Web4Site cql-text.js/cql-ask.js must not acquire a second query engine. Changes to query semantics belong in the backend.

## Plain-class and stateless transactions

CosmicPocoContext exposes BeginTransactionAsync, CommitTransactionAsync, RollbackTransactionAsync and asynchronous disposal through its existing private session. Shared acknowledgement publication exposes generated logical keys only after commit; rollback retains pending plain objects. Edits made after a private flush remain pending after commit. Sequence/HiLo reservation retains its existing allocation contract and may leave gaps on rollback.

CosmicStatelessSession exposes the same explicit native transaction lifecycle without a hidden tracking session or identity map. Precreated LINQ/scalar queries, Get and Read execute on the captured native owner and return fresh authorized values. Write operations are explicit and conditional. A submitted source stays leased until completion; another write uses a fresh detached snapshot rather than reusing the leased object. Each operation publishes its own acknowledged snapshot, so different source objects for the same identity are not silently synchronized. Rollback leaves caller identity/revision unchanged. Set update/delete/insert-select statements remain pinned to their starting read owner and reject a changed owner before writing. Provisional saves/deletes never claim acknowledgement before commit.

Core7e7b82a6 additionally preserves known native commit acknowledgement when caller publication fails; exact source d6ea1606 passed46193439931,46193440019 and46193477818 with all52entries inspected. Such an error requires reconciliation and must never replay the committed write. O03 is complete for explicit native begin/commit/rollback spanning calls. Separate savepoint, isolation configuration, distributed enlistment and temporal-split capabilities remain open.

## Explicit native pessimistic WRITE locks

After starting a held native transaction, call `AcquireWriteLockAsync(nativeId, originalProviderRevision)` on the low-level transaction, `CosmicSession`, stateless session or POCO context. Acquire before staging writes. The acknowledgement exposes identity, original revision, authority and actual lock scope; it is not an `IsSaved` result, a refreshed entity or a new permission grant.

The initial profile permits the stored creator only. Public reads and shared/inherited grants do not grant lock access in this profile. Private current-authority snapshots are checked before and after acquisition; values, metadata, provider revision and outbox/history remain unchanged. Failure after dispatch faults the owner; explicitly roll back before proceeding. No automatic retry, failover or cache/mutex substitutes.

MongoDB uses a real held-session document mutation with conditional removal of a reserved temporary field before decoding. Neo4j uses native SET/REMOVE under the existing WRITE transaction. Locks remain native transaction-owned until commit/rollback. SQLite reports its existing BEGIN IMMEDIATE whole-database write reservation as Database scope; Mongo/Neo report Record scope. Native server timeouts have their own granularity; there is no fairness or strict shorter per-lock deadline promise.

Native3store acceptance46208129795/Core26dc1aee verifies real writer exclusion, release after rollback/commit, permission and original-revision refusal, unchanged values and stateful/stateless calls. The POCO forwarder is compile-bound in this cohort; extended grants/read-lock modes are not advertised. Deployment is tracked separately from native CI acceptance.
