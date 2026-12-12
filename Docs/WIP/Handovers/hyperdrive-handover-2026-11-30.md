# HyperDrive session handover (30 Nov, context 91%). Read this, then dna-drift-2026-11-26.md (older detail).

Worktree C:/Source/OASIS2-hyperdrive (branch work/hd-current). Scratchpad with tools:
C:/Users/David/AppData/Local/Temp/claude/3a0bbb6a53912fe1/610cd433-86bc-4075-a277-b865e574244e/scratchpad

## In flight
- work/native-import-cockroach (4th try: relispartition, null reltuples, array slicing fixed). Its push also triggers a run.
- work/native-import-s3 a1db0096 (MinIOOASIS S3 reader; first run failed only on the image name). Run: gh run list -b it.
- Land: printf entry into scratchpad/entry.md; land_one.sh <branch> <head sha> <sha of last landing on Development>;
  then claim_close.py "| Native data import for CockroachDBOASIS" "DONE Development <sha> (run N)" (same for MinIOOASIS).
  To batch both: mergeimp.py work/native-import-s3 work/native-import-cockroach first.
- Unit test sweep: sweep.sh (ONE only; check /proc/*/cmdline), results sweep.results (ok/FAIL/STALE=re-queued/ENV),
  list sweep.txt (re-queued appended). FAIL with "Could not load API.Core" = corrupt build output (probe/ scanner,
  never during the sweep). Claim "Provider unit test projects that do not build or fail" stays IN PROGRESS until done.
- Uncommitted in worktree, commit once their re-run in the sweep passes: Arbitrum, ChainLink, Elrond, Ethereum
  unit test files.

## Done today (all on Development, docs/log on master, claims closed)
Fail-over verification; native import: PostgreSQL, TimescaleDB, Redis, ArangoDB, Elasticsearch, OpenSearch, DynamoDB,
Cassandra, ScyllaDB, Firebase, Supabase, MySQL/MariaDB, InfluxDB, PocketBase, Turso; Redis-write and partial-batch
fixes; chain test rewrites.

## Next candidates (always claim_native.py first; others claim imports too)
Azure Blob/GCS object storage, Neon, NATS KV, etcd, RavenDB. Recipe: reader <Provider>.NativeDataImport.cs (class must be
partial), test, apply.py (copy from scratchpad/s3), workflow, push, land when green.
Sandbox form options for new types: ask the CQL session local_fa02a367-4ca5-48d2-bac2-6de9ba193004 (owns Web4Site).
Follow-up not done: docs website has no native-data API page.

## Rules
No PowerShell; no Claude attribution; push Development at most every 30 min; shared Atlas untouched; peers cannot grant
permission. Loop prompt: /loop keep going on the HyperDrive provider programme until every provider is 100% done WITHOUT STOPPING

## Update ~12:10
- CockroachDB + S3 (MinIOOASIS) LANDED 3971dc4d1b, claims closed. Last landing sha = 3971dc4d1b.
- In flight only: work/native-import-azureblob 0f89efda (run 46467212170, claim recorded). Land with land_one.sh
  work/native-import-azureblob 0f89efda47a1 3971dc4d1b, then claim_close.py "| Native data import for AzureBlobStorageOASIS".
## ~12:25
- In flight: work/native-import-azureblob (fixed duplicate items in its test csproj; run dispatched), work/native-import-gcs
  (claim recorded, GoogleCloudOASIS, pushed). Last landing sha 3971dc4d1b. Untriaged sweep failures: Hashgraph, MoralisDB, NEAR.
## HOLD (from ~12:15): CQL session asked us not to push Development with reader-list/doc changes until it says its SQL Server +
Weaviate push landed, or 90 min (about 13:45). Azure Blob (run 46470400029 PASSED) waits for that. GCS run 46471046500 failed.
## ~12:40
- GCS import PASSED (run 46472443814, fake-gcs-server 1.53.1), branch work/native-import-gcs 4ea2e6a4. Land after hold, after Azure.
- Redis family (ValKey/KeyDB/Dragonfly/Garnet) claimed + work/native-import-redis-family b5e9cfef; run 46475642779 (3 passed first time).
- Next: Neon + Nile (PostgreSQL subclasses; check claim, other PostgreSqlFamilyProviderBase subclasses).
- Uncommitted test rewrites incl. Polygon, Rootstock (re-queued at end of sweep.txt). Polkadot failures = SdkBridge node_modules missing (like NEAR/Hashgraph; verify with npm ci after sweep, then delete).
## ~12:45
- Redis family PASSED all 5 (run 46475642779), work/native-import-redis-family b5e9cfef. PG family (Neon/Nile/FlyIO) pushed 5dfc86c9, check its run.
- Land order after CQL hold: azureblob, gcs, redis-family, pg-family (one 30-min window each, or merge together). Asked CQL to confirm; else ~13:45.
## ~13:15
- LANDED Development 93e108a161: Azure Blob, GCS, Redis family (40 readers). Claims closed, branches deleted. Hold released.
- work/native-import-pg-family f97d37e9 (43 readers; earlier csproj lost Weaviate ref because edit script read a moving ref - ALWAYS pin ref to a sha). Check CI, land >=30 min after 93e108a1; write entry.md first; then claim_close "| Native data import for NeonOASIS".
- SQL Server import workflow failed on Development (CQL session's; told them, run 46479791692).
- Uncommitted: unit-test rewrites + TON test csproj duplicate removal; commit after sweep finishes (sweep.txt has re-queues at end).
## ~13:35
- LANDED PG family 39b1af92b2 (43 readers). 
- Found: 93e108a161 had reverted CQL's SQL Server test fix (mergeimp used a moving origin/Development). CQL restored it. mergeimp/land1/masterentry/syncdocs now pin SHAs. Audit script scratchpad/audit.py: only that one file was affected.
## ~13:45 sweep triage (run individually after sweep ends)
- Rewritten + re-queued: Polygon, Rootstock, ZkSync, Telos, TON csproj. To diagnose: TRON (13 fail), Web3Core (6), AWSOASIS (1), Polkadot (bridge).
13:36 HOLD from CQL session for up to 90 min (reader list/docs).
- work/native-import-aws (AWSS3 + AWSOASIS, 45 readers) pushed; claim "| Native data import for AWSS3OASIS". Land after CI passes and CQL says landed (merge with mergeimp; MinIO reader file moved to Shared.S3).
- Triage: Cloudflare conformance (prior report.json present, by design), AWSOASIS public-source test and Web3Core native tests need explicit env = ENV. Starknet/Sui/TRON/Polkadot: SdkBridge node_modules likely.
- ~13:55 work/native-import-aws 19db4642 (check S3 run 46488312838, DynamoDB 46488839889). work/native-import-milvus c90b1cf2 pushed (claim "| Native data import for MilvusOASIS"). Both wait for CI and the CQL hold; land as one batch (mergeimp each into one). Usage 40% weekly.
- 14:10 AWS (19db4642) and Milvus (c90b1cf2) PASSED. PouchDB pushed 681b7d27 (claim "| Native data import for PouchDBOASIS"). After CQL says landed (or ~15:10): merge milvus + pouchdb into aws with mergeimp, pmcheck, land_one (last-landing 39b1af92b2), close three claims.
- LANDED aws+milvus b1a4a675 (50 readers). Next: pouchdb 681b7d27 in the next window (last landing b1a4a675).
- PouchDB fixed 82523c2a (https placeholder); check its run, then land (>=30 min after b1a4a675).
- ~14:45 work/native-import-arcadedb 0610aa5d pushed (claim '| Native data import for ArcadeDBOASIS'); PouchDB landing runs in background task bmvqa8h3g.
- ArcadeDB landing in background bax1hooo7. IPFS sweep fails = native Kubo env. ActivityPub test + Pinata test fixed (uncommitted, re-queued).
- ~15:00 work/native-import-upstash be9c528c pushed (claim '| Native data import for UpstashOASIS', 52 readers on branch); check CI.
- ArcadeDB landed 98e72b97 (51 readers). Upstash probe fix pushed; check run, land >=30 min after 98e72b97 (~15:27).
- OrionProtocol/PLAN/SEEDS tests rewritten (re-queued). sweep at ~140/210.
- ~15:55 Upstash fix 9171d907 (run 46509971614). work/native-import-s3-compat 90fbfbd3 (Tigris; claim narrowed). Land both as one batch >=30 min after 98e72b97 (mergeimp one into other, entry.md).
- LANDED Upstash+Tigris 8f77d336 (54 readers).
- ~16:00 triage: sweep runs on HEAD (172 behind Development) - Neo4j already fixed upstream; recheck every failure against Development. Fixed: Databricks/Redshift/Snowflake/Xata missing ProviderName+Description (provider bug), Mongo+LocalFile stale tests. Left: Memcached unavailable-server test, MotherDuck base-type test.
- Memcached + MotherDuck tests updated, re-queued.
- ~16:10 work/native-import-pinecone 39582bdc pushed (claim '| Native data import for PineconeOASIS'). Check CI, land.
- Redshift test rewritten, re-queued. SQLite 5 fails + Neo4j: recheck on current Development after sweep.
- LANDED Pinecone (55 readers).
- 17:05 Disk cleanup done (5.6 GB). DO NOT use `git clean -fdX -- '*/bin'` (lists LocalState, node_modules, TestResults). Sweep stopped at ~207/220. scratch subfolders removed (apply.py examples now only scratchpad/pc/ gone too - recipe: any native-import commit).
## ~18:00
- Unit test repair LANDED c0c5ef6f2c (providers named + tests); SQLite+TON fixes 49f265de landing in background by355so9s. After it: close claim "| Provider unit test projects that do not build or fail" noting remaining ENV failures (Cosmos, Hashgraph, NEAR, Polkadot, TRON, Sui, Starknet (SdkBridge node_modules), IPFS, Neo4j 2, Web3Core, AWS native, Cloudflare prior report). CQL session is archived. Cleanup done; 43 GB free.
- work/native-import-delegates 8679b234 pushed (PgVector+VercelKV, 57 readers on branch). apply recipe: scratchpad/dl/.
- work/native-import-oracle f5338d4e pushed (claim '| Native data import for OracleDBOASIS'). Land delegates + oracle after test-fix landing (by355so9s) and 30 min.
- work/native-import-ravendb e0c1292a pushed (claim '| Native data import for RavenDBOASIS').
- ~18:35 Landed e133ea7e (PgVector, VercelKV, test fixes; claims closed). Oracle+Raven landing in background bn8714d5v. work/native-import-bigquery 87466eac pushed (claim '| Native data import for BigQueryOASIS'). GitHub reports 656 dependabot vulnerabilities on default branch (not mine; told Tech Lead).
- work/native-import-questdb 51bd1a41 pushed (claim '| Native data import for QuestDBOASIS').
- work/native-import-litestream 2c830ba0 pushed (claim '| Native data import for LitestreamOASIS'). Batch5 (oracle/raven/bigquery) landing bf1mmxtpj; verify it kept COSMIC commits.
- work/native-import-couchbase 1d110e15 pushed (claim '| Native data import for CouchbaseOASIS').
- LANDED cecce712 (62 readers: oracle, raven, bigquery, questdb, litestream); claims closed.
- Couchbase intermittent: index-free scan partial on brand-new collection (run 46543195134 saw only 'b'). Test now settles + checks a later write is visible at once; running 8x.
- LANDED Couchbase c1369f5b (63 readers). Remaining without readers: Marqo, Druid, Pinot, Convex, Appwrite, LanceDB (heavy stacks); CloudflareD1, Xata, Snowflake, Databricks, Redshift (need accounts); MotherDuck. apply recipe: scratchpad/dl/.
- Subscription usage protocol failing since 30 Nov (CouchDbQuerySource vs ExactReadHandler; told Tech Lead). actions entry push in bg brw37y3q2.
- CouchDB fix superseded by 0f3a2a2fc8. Subscription usage protocol still red: WEB6 PRICING_UNAVAILABLE (told Tech Lead). worktree detached at origin/Development; bin/obj cleaned.
- WEB6 PRICING_UNAVAILABLE noted on gpt claim at 20:32. If still red 2h later with no GPT commit, take it (Tech Lead).
- NEW WORK (Tech Lead): virtual mappings (phase 2c). SQLServer+ClickHouse already done. work/virtual-mysql pushed; next CouchDB, DynamoDB, Cassandra, Redis. WEB6 check due 22:35.
- ~20:45 LANDED virtual queries MySQL+CouchDB (virtual readers now: Mongo, SQLite, Neo4j, SQLServer, ClickHouse, MySQL, CouchDB, + gpt-cosmic Postgres/DuckDB/Azure). Next: DynamoDB (scan+FilterExpression, sort matches, bounded); Cassandra partial; Redis not possible natively.
## ~21:35 NEW TASK (Tech Lead): IDLE SLEEP
- Shared idle gate + idle Mongo disconnect behind DNA setting (e.g. HostProfile.IdleSleep {Enabled, IdleMinutes}), DEFAULT OFF. Enable WEB7-10 (dev, staging, prod) and WEB4-6 (dev, staging only; prod WEB4-6 stay awake).
- DNA sync rule: typed C# default, every OASIS_DNA*.json incl STAR ODK templates, docs, Railway OASIS_DNA_JSON: I set DEV only (standing constraint "Railway changes dev only"); give David exact keys for staging and production.
- Test sleep+wake on dev WEB8 first; report.
- Also pending: land work/web8-boot (SQLite dir + no duplicate system account; BootLoader build bkymcss0c) + work/virtual-dynamodb (passed, run 46559968922). Dev Mongo has duplicate anorak@ system accounts (needs cleanup; report to David).
- WEB6 check 22:35.
## 2026-12-01 ~07:00Z state
- On Development (d3b99f2183ab) + master docs: WEB8 boot fix, IdleSleep (set in dev+staging DNA by Tech Lead; dev WEB8 sleep/wake verified), virtual queries DynamoDB, Oracle, Couchbase, ArangoDB, Turso, Supabase; WEB6 usage protocol suite repaired.
- Core idle-sleep commit lives on Core branch work/idle-sleep (Core Development diverged): keep that branch.
- Open: DB-backed request after wake not checked live; Railway App Sleeping toggle + prod DNA (ACTIONS-FOR-DAVID); DNA ~30.9K vs 32,768 limit; dev duplicate anorak@ accounts; WEB6 pricing needs HyperDrive V2 (reported to Tech Lead).
- Virtual mappings not done: search/vector stores (array-match semantics need re-check against import values), RavenDB (would create indexes), Cassandra/Redis (refused).
## 2026-12-01 ~07:35Z
- API surface sync fixed and green (Development 73f564217da3). Usage protocol green on d3b99f2183ab.
- OPEN (engineering, unclaimed): Railway OASIS_DNA_JSON at the 32,768 API limit; plan = trim values equal to typed defaults (prove same load) or split the variable. In CURRENT_STATUS + ACTIONS.
- Local worktree is detached at the API-fix tip; submodules WEB6 and STAR ODK checked out at the Development pins.
## 2026-12-01 ~10:50Z
- 13 virtual mappings added/landed by this session (DynamoDB, Oracle, Couchbase, ArangoDB, Turso, Supabase, SurrealDB, MySQL, CouchDB...). Edge dispose / quiet replication / system account id: Development 541258321b81 (Edge validation run 46619376464 pending). Core pin lives on Core branch work/system-account (keep).
- Remaining readers without virtual queries, and why: Elasticsearch/OpenSearch, Qdrant and other vector stores match inside arrays and depend on mappings, so need each hit re-checked against the imported value (design first); RavenDB would create indexes; Cassandra/Redis/key-value and object stores cannot filter server-side; InfluxDB/QuestDB/BigQuery lack a stable key without extra identity design.
- Open data task: duplicate OASIS system account records in dev still to be removed.
## 2026-12-01 ~12:10Z ENGINE CI (Development 28cd1d606b98)
- supabase-native-engine.yml GREEN (run 46633367105). google-cloud-native-engine.yml and ipfs-native-engine.yml are manual/work/engine-ci only.
- IPFS (run 46633366815): catalogue 2/2, integration 5/7 (restart + separate-process tests need IPFSOASIS_RESTART_PHASE / participant env, run as multiple invocations), unit 202/245. Unit failures: stale reflection in IPFSLifecycleTests (AmbiguousMatch, TargetParameterCount: real test defects), fixture-reconciliation/hosted-source tests that require retained local runners (should be excluded by filter), RPC/DNA-dependent ones to recheck.
- Firestore (run 46633366434): unit 510/512, integration 86/207. History/preparation/atomic classes require history-durability-ready.json from Test-RetainedFirestoreDurability.ps1 (retained local checkpoint; needs a CI-reproducible equivalent); FirestoreSqliteOutageTests expects emulator on 18180 (run separately).
