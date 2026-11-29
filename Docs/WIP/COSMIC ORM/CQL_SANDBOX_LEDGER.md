# CQL sandbox workstream ledger

Branch `work/cql-sandbox-providers` (worktree `C:\Source\OASIS2-cql-sandbox`). This workstream covers the live WEB4 CQL sandbox and provider CQL demos. ORM/EF parity rows belong to the COSMIC ORM roadmap session in `C:\Source\OASIS2`.

## Progress

- Done: 14 of 15 priority providers have a live sandbox demo. The live sweep on 24 Nov passed 208/208 presets across 107 providers.
- Done since last update: InfluxDB/Weaviate hosted registrations (Development `59094ffc`, by the roadmap session); confirmed CI green.
- HoloOASIS cold start: the timing log (Development `d0e8cc33`) shows conductor connect 2.2s, then 96.1s for the persisted cell to start running (Holochain network join), then about 1s to install, activate and check the fixture, about 98s in all. That is inside the 480s budget. The earlier 7-minute boot could not be measured after the fact; the log line will show which phase is slow if it happens again.
- Done: browser check of the live CQL Playground (HoloOASIS returns its 3 teaching records). Web4Site 6930aff removes 49 laptop-only pwsh launcher steps from the public page; Web4Site f301621 adds sample records so the built-in MongoDB/SQLite/Neo4j presets return rows for new visitors (verified live). Both are on Web4Site `work/cosmic-cql`; public promotion waits on David.
- First federation sweep: 129 of 208 passed in the first run; the failures were an expired test token and a WEB4 redeploy mid-run. Optimism, Linea and Scroll pass on retry.
- In progress: full live sweep (rows + federation) after the deploys settle; IPFS/SOLID/ActivityPub test projects build fix.
- Next 3: fix anything the full sweep finds; IPFS test-project build; next unclaimed sandbox item.

## Blockers

- Ask Your Data tab: the code is finished on Web4Site `work/cosmic-cql`, but WEB6 dev has no zero-price model route (`WEB6_FREE_ROUTE_UNAVAILABLE`). David needs to add a Gemini free key, an OpenRouter key or an Ollama endpoint (ACTIONS-FOR-DAVID, "WEB6 Ask your data Development demo entitlement").
- Blockscout sometimes shows unavailable after a restart because a public read takes more than 15s during its one startup activation. Retries cover only 5xx errors by design; no code change, it recovers on a later restart.

- TRON: needs a TronGrid API key from David (`COSMIC_TRON_PUBLIC_READER_KEY`, see ACTIONS-FOR-DAVID.md).
- InfluxDB/Weaviate live demos: need hosted accounts and read-only tokens from David (ACTIONS-FOR-DAVID.md, "Hosted InfluxDB and Weaviate read-only CQL sources").
- HyperDrive session answers (24 Nov): the IPFS catalogue root reset on every boot is fixed on `work/hyperdrive-triad` (`f4bd7089`, new DNA key `IPFSOASIS.CatalogueRootPointerPath`) and deploys with its next batch. The Neo4j->SQLite sequence 14 hold is the designed hold and waits on David's approval (ACTIONS-FOR-DAVID I1).
- Originally handed to the HyperDrive session on 24 Nov: live replication Neo4j->SQLite blocked at sequence 14 (`COSMIC_REPLICA_LINEAGE_CONFLICT`), and the IPFS replication source has no persisted catalogue identity.
- Legacy Neo4j->SQLite backlog (25 Nov): after I1, sequences 15-40 were frozen to the pre-V2 target id and held one at a
  time as COSMIC_REPLICATION_ROUTE_UNBOUND. With Development 091b3998 deployed, all 26 were resolved on dev, oldest first,
  through the reviewed commands. 15 were retired because SQLite already held newer versions (roots 715eb09e at v18 and
  8a5b0867 at v13). 11 were installed as baselines because SQLite did not have the root (seq 18-23, 26-28, 34, 37). Every
  run exited 0. Re-inspection shows them Completed, with the installed roots present in SQLite. Requests are kept on the
  dev volume under /data/COSMIC/ReplicaRepair/legacy/. 535/543 untouched.
- Paused 26 Nov 2026 (weekly usage 90%). Stopped after: Blockscout single read budget (Development 71232347), CQL query-phase elapsed diagnostics (19df1d4a) plus ONODEManager pin fix (4907a46a), and native payload in demo copies (Web4Site 4b6ed77). Next on resume: AFTER_DEMO_BACKLOG "Virtual Holons and hybrid import", or typed native scalars in demo copies.

## Live check of the server-side text endpoints, 29 Nov 2026 (dev 2e1117ad)

- `POST /api/data/query-cql/sql`: compiles and runs on SQLite (200); `execute:false` returns the statement; non-SELECT and
  unknown providers are refused with clear messages. `FROM` takes provider names, for example `FROM SQLLiteDBOASIS`.
- Sandbox page (public site, demo session): session starts, 105 sources load, SQL box runs SQLite.
- BROKEN: every MongoDB CQL read (Rows, COUNT, Federation, typed and SQL) returns 503 with Mongo code 8000. Likely cause:
  since the 29 Nov concrete-type change, every Mongo read opens a Snapshot session and captures the concrete catalogue,
  even when nothing is enrolled; shared Atlas rejects it. Handed to gpt-cosmic through the Tech Lead.
- Neo4j on dev is unavailable by design (Railway deployments stopped to cut cost). The page hides the three-store
  federation preset while it is down.
- `POST /ask`: reaches WEB6 but cannot draft (no free model route; daily-allowance refusal for a new demo avatar). Waits
  on the WEB6 free-route key already in ACTIONS-FOR-DAVID.

- RESOLVED 29 Nov: MongoDB CQL outage fixed by Development 8d287301 (unenrolled reads skip the concrete-catalogue
  capture; profiler regression test on a local replica set, which fails without the fix). Verified on dev 4aa724d68: rows,
  COUNT, projection and federation reads return 200, no Mongo errors in logs. Follow-up cb6f4a6d6b7: cancellation is reported
  as cancelled again, and MongoDBOASIS unit tests are 647 passed, 1 skipped (were 18 failing).
