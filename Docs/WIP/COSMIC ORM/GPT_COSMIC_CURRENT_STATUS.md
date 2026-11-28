# COSMIC current status

Updated 28 November 2026; gpt-cosmic; feature work/gpt-q50. Main **148/168**, extension **4/13**. Full O03/M04 remain open.

## Verified Development release

Development edc68d6e155f52faf6704cb04fd93a148d9632cc pins qualified Core a784031cd8913bf6194727dc7f9fb49145967b63. Published 19:21:24 UTC; Railway 959f84ce-8bb9-49b5-909c-c5c6ef79555a is SUCCESS at that exact parent revision. Native source 3a22c244 passed held46178660548 (12 tests), paired46178660569 (20 compiler/15 native), XML46178662761 (18 native/2 controls), WEB4 builds and exact cleanup. All 52 artifact entries independently inspected in memory. Graph, key and final-delete transaction slices plus XML component bags verified on MongoDB/SQLite/Neo4j. This confirms deployment revision, not additional hosted data acceptance. Peer Core Development17a22e33 remains untouched; parent pins the separately qualified feature Core. No staging/production deployment.

## Current qualification

Root adf125145062f2a94fc3f2a561f917c7185d7b37 / Core4e3b5a2b adds detached native temporal reads and ordinary detached split hydration while preserving tracked pending values. Held46181667872, paired46181667825 and XML46181672516 are running. Same native session journey:51 proof groups/75 timings/8 cleanup IDs/8 acknowledged operations per store. No acceptance until exact gates and reports pass. Earlier SQLite fixture incorrectly started a second writer before owner rollback; fixture ordering fixed without changing SDK timeout or isolation. Held split and temporal split remain explicitly refused pending complete ownership/version semantics.

## Remaining and backend ownership

20 main rows remain open, including full O03 transaction combinations and full M04 XML relationships/schema/type/generator support. SQL/AI query engines are backend-owned at POST /api/data/query-cql/sql and /ask. Browser cql-text.js/cql-ask.js remain unchanged. Preserve accepted cohorts and the full provider/import/virtual/hybrid roadmap.

## Isolation and cleanup

No shared Atlas/PIPER operations, protected535/543 changes, local builds, runtime installs, database copies, worktrees or downloaded archives. CI uses disposable isolated stores. Compact receipts retained; artifact buffers released. Last measured free disk34.26GiB. No new owner actions. Physical shared dirty Root checkout untouched; canonical task source is the feature ref.
