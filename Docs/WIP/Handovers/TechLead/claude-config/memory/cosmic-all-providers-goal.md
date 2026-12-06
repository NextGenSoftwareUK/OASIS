---
name: cosmic-all-providers-goal
description: "After EF/NHibernate parity (CQL_PARITY_CHECKLIST 164 rows on MongoDB/SQLite/Neo4j), COSMIC ORM must work on ALL providers"
metadata:
  node_type: memory
  type: project
  originSessionId: 90f1dde4-e101-4ac5-8c00-d4786bbfff76
  modified: 2026-11-26T07:20:36.286Z
---

Phase 1: the COSMIC ORM parity checklist, `Docs/WIP/COSMIC ORM/CQL_PARITY_CHECKLIST.md`. The authoritative count (from 2026-11-29) is rows with ✅ in all three store columns across the five parity sections, with COSMIC extensions counted separately and not-applicable rows excluded: 153/168 on 29 Nov; 168/168 reached 2026-12-01 (CI 46801921773, Development 841a94ff); extensions 7/13. Phase 2b on 2026-12-01: 244 native cells across 29 providers; recommendation 3 (per-write replication status) natively verified on 9/9 outboxes. (The earlier 130/164 used an older table.) It is verified natively on MongoDB, SQLite and Neo4j.

Phase 2, which David asked for on 2026-11-26: every checklist feature must work on ALL OASIS storage providers, not just the three. Use native translation where the provider can do it, and an honest fallback (for example in-memory evaluation over the provider's reads, clearly flagged) where it can't. Track it as a provider × feature matrix in done/total form.

**Why:** David wants COSMIC to be the ORM for every provider HyperDrive supports (about 234 provider projects; about 115 pass native storage so far, and the rest are being completed by the HyperDrive work).

**How to apply:** When phase 1 finishes, or when sessions resume after the weekly reset, start phase 2 straight away without asking. Begin with the priority providers, breadth first. Report progress as done/total.

Also part of phase 2 (David, 2026-11-26): the WEB4 sandbox offers three query modes. JSON CQL is on the API (`POST /api/data/query-cql*`). The SQL-like syntax (Web4Site `cql-text.js`) and the free-text Ask mode (Web4Site `cql-ask.js`, which turns a question into SQL-like text through WEB6 `/v1/complete`) exist only in the sandbox page's JavaScript. Both must become WEB4 API endpoints: a server-side SQL-like parser that compiles to the existing CQL requests, and a free-text endpoint that translates through WEB6. Add them to the SDK, Postman, docs and the STAR CLI, and give them the same validation and usage metering as JSON CQL.

Virtual holons and native data (checked 2026-11-26): native data import (`INativeDataImportProvider`, `NATIVE_DATA_IMPORT.md`) is implemented for 8/234 providers (MongoDB, SQLite, Neo4j, Azure Cosmos DB, SOLID, ActivityPub, IPFS, Solana). Virtual mappings (`/api/native-data/{provider}/virtual-mappings/prepare|query|snapshot`), which query native data in place without importing it, work on 3/234 (MongoDB, SQLite, Neo4j), and only on whitelisted sandbox demo sources (`CqlV1Providers.VirtualMappings.cs`). Phase 2 includes extending both to every provider and opening virtual mappings to any source the user maps.

Overall goal (David, 2026-11-26; he is now paying $120 for Claude and $100 for GPT to get it out the door): a full end-to-end OASIS demo. Make quests, a cross-game quest line and GeoNFTs in STARNET; see and play them in ODOOM, OQUAKE and Our World through OGEngine (already working, with videos); watch progress in OPORTAL; move between games in the Omniverse Hub/HUD; show HyperDrive and CQL in the WEB4 sandbox, AI in the WEB6 sandbox and Holochain in the HoloNET sandbox. The plan and its work order are in Docs/WIP/Release and Status/END_TO_END_DEMO_PLAN.md.

Railway Neo4j stopped (2026-11-26, to save money; David: nobody uses it yet). The production and dev Neo4j deployments were stopped through the Railway API; the data volume is kept. Neo4jOASIS deliberately stays in the HyperDrive replication, fail-over and load-balancing lists: David wants HyperDrive to fail over around it, which also tests fail-over. Expect held replication deliveries for Neo4j. COSMIC CI is unaffected because it uses its own Neo4j containers. To bring it back: redeploy the Neo4j service in Railway.

Railway cost changes (2026-11-26, approved by David): DOTNET_gcServer=0 and DOTNET_GCConserveMemory=5 set on WEB4–WEB10 in production, dev and staging. App sleeping (sleepApplication) enabled on WEB4–WEB10 in all three environments. Expect cold-start delays of a few seconds after idle, and background work (HyperDrive replication, scheduled jobs) only running while a service is awake. Production WEB4 held about 2.2 GB before. A follow-up task is to profile why: probably every provider is loaded at start-up.
Also on 2026-11-26: Railway Watch Paths set to ["**","!Docs/**","!**/*.md","!.github/**"] on WEB4–WEB10 in all three environments, so docs-only pushes no longer redeploy (the ACTIONS-FOR-DAVID "Railway Watch Paths" item is done). Memory limits set: WEB4 3 GB, WEB5 and WEB6 1 GB, WEB7–WEB10 0.5 GB. If a service is killed for running out of memory, raise its limit.
