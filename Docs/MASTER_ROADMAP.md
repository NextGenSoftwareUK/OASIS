# OASIS Master Roadmap and Progress Tracker

This is the one place to track every open track of work toward the full OASIS end-to-end demo. Progress is always written as done/total. Each session updates its own rows whenever it pushes. The detailed matrices are in the linked documents.

Last updated: 2026-12-02

## Tracks

| # | Track | Owner session | Progress | Detail document |
|---|---|---|---|---|
| 1 | COSMIC parity, core matrix | COSMIC | 168/168 (done 2026-12-01) | `Docs/WIP/COSMIC ORM/CQL_COMPLETION_ROADMAP.md` |
| 2 | COSMIC extensions | COSMIC | 9/13 (open: X07 KMS account from David; X10, X10a, X10b hosted acceptance) | `Docs/WIP/COSMIC ORM/COSMIC_ORM_IMPLEMENTATION_ROADMAP.md` |
| 3 | Phase 2: every parity feature on every provider (native SQL, JSON and AI/free-text search) | COSMIC | CQL query in source: 133/248 provider projects (SQL and Ask compile to the same CQL); native CQL CI-verified on 58/248 (list in PHASE2_PROVIDER_MATRIX.md) | `Docs/WIP/COSMIC ORM/PHASE2_PROVIDER_MATRIX.md` |
| 4 | Import and virtual mapping on every provider | COSMIC | native import in source: 41/248 provider projects; general virtual mapping 3/248 (MongoDB, SQLite, Neo4j) | `Docs/WIP/COSMIC ORM/PHASE2_PROVIDER_MATRIX.md` |
| 5 | HyperDrive per provider: auto failover, replication and load balancing, proven end to end | HyperDrive | 36/489 cells (163 storage providers x 3 features). The shared runner `HyperDriveFeatureConformance` is wired into 117 native provider tests. CI proved 30/33 cells on 11 real engines (Avalanche, BNB Chain, Cassandra, CockroachDB, Meilisearch, Milvus, SEEDS, Scuttlebutt, TRON and Weaviate pass all three; Firebase rerun pending), plus 6 earlier cells (MongoDB, IPFS). Passing tests hide the result line, so workflow verbosity is now detailed; the rest report as workflows re-run. Table: `Docs/WIP/HyperDrive-Providers/HYPERDRIVE_FEATURE_MATRIX.md` | `Docs/WIP/HyperDrive-Providers/PROVIDER_MATRIX.md` |
| 6 | Provider completeness: every interface method real (real SDK, client or API; no stubs or TODOs) with an end-to-end test | Provider completeness | 11349/12003 methods done (654 not done: stubs plus N/A claims still awaiting an official-source citation; 254 providers); e2e tests passed in CI 11/12003 (Flow x4 incl. FLOW send, Connext x4, ChainLink x2, Waku SaveHolons on a real nwaku node) | `Docs/Devs/Provider-Completeness-Matrix.md` |
| 7 | TestHarness full pass | TestHarness | 115/145 | TestHarness work log |
| 9 | WEB4 CQL sandbox: every provider end to end (API, browser, original-owner private paired browser, replica) | COSMIC | 62/226 providers | `Docs/WIP/COSMIC ORM/SANDBOX_PROVIDER_DEMO_ROADMAP.md` |
| 8 | Dependency security alerts | done | 570/592 (the rest are Dependabot dismissals for David) | GitHub Dependabot |

## Blocked on David

The master list is `Docs/WIP/Release and Status/ACTIONS-FOR-DAVID.md`. Every session adds its blocked items there; the summary below points to it.

Each session adds the exact item here: which account, key or decision, and what it unblocks.

- Harness test accounts (about 29 tests): list kept by TestHarness
- Schema steps (copy-ready commands already given)
- Dependabot dismissals (22)
- DNS CNAMEs
- npm publish of the SDKs and MCP server
- AI allowance for the dev WEB6 Ask mode
- Optional: the GitHub environment Railway tokens for the gated release workflow

## Rules for updating

- Write progress only as done/total, and set a real total as soon as it is known.
- Update your row and its detail document in the same push as the work.
- Docs go on both Development and master.
