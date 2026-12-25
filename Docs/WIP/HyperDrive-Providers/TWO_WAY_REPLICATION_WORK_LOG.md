# Two-way replication: work log

## 2026-12-25: stage 2, accounts (Claude)

Branch `work/warp-two-way-accounts`, from `work/warp-two-way` with `merge/live-fixes` merged in.

Done: account queue interface and delivery in Core; MongoDB and SQLite queues; worker call; the
`ReplicateAccountsDurably` setting (default off) in the DNA class, templates and reference; unit tests for the session
rules; an outage test with MongoDB stopped.

Result: not compiled or run yet.

Open: build and run the tests in CI; a test harness step; SQLite queue unit tests; settling held rows; Neo4j; the limits
listed in the design document; docs onto Development and master when the branch lands.
