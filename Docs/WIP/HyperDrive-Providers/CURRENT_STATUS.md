# HyperDrive/provider current status

- 2026-12-05 - Track 5 CI triage after the API reset, Warp (Claude). Commits a0301041f3 and bf1adf76d8.
  - BigQuery: the emulator only had the `app` dataset; the workflow now creates `oasis_hyperdrive` before the test.
  - Convex: `ghcr.io/get-convex/convex-backend` now denies pulls; the image moved to `ghcr.io/convex/convex-backend`
    (the official self-hosted docker-compose).
  - SOLID: the pod provisioning sent `Content-Type: application/json` on GETs, and Community Solid Server 7.1.8 answers 500
    ("Unexpected end of JSON input"). Reproduced in Docker; it now sends the header only on POSTs.
  - Convex now passes in CI.
  - Later the same day (8e493a04cb to cf7724cdc8):
    - SOLID: CSS 7 also refuses a pod for an account with no login method; CI registers a throwaway password login first.
      The build then failed on HoloNET-ORM because the workflow never checked out the pinned HoloNET client; it does now.
    - Holo Unity and Desktop: HoloOASIS created its admin client with HoloNET's defaults, which auto-start and auto-shut
      down a conductor. A caller-owned URI now does neither. Both workflows now also rerun on HoloOASIS provider changes.
    - Holo "iroh connect timed out" in get_links: the CI sandbox used Holochain's public dev bootstrap and an iroh canary
      relay (60 s timeout). `test_holonet_live_release.ps1` now creates it with the memory transport and a closed loopback
      bootstrap, so the test conductor never depends on the internet.
    - BigQuery: the graph-write error now includes its root exception. That showed the emulator (zetasqlite) mistranslates
      a MERGE whose source is a FROM-less subquery; the source is now a one-row `UNNEST([STRUCT(...)])` with explicit
      STRING casts, which is valid BigQuery too (252ec68fd0).
  - CI confirmed: SOLID passes (run 47488376487), Holo Unity passes with clean teardown (run 47488472657).
  - OPEN: CI confirmation for BigQuery and Holo Desktop (the Desktop workflow now also reruns on the fixture script).

- 2026-12-05 - Provider test-project gaps (TEST_COVERAGE_INVENTORY, Blockchain and Network), Warp (Claude). Commits 035c6a26eb
  and 9384a8bcc7.
  - 38 new projects, all added to The OASIS.sln (Biconomy, XMTP, ZeroDev and Pimlico providers were also missing from it):
    - 35 UnitTests projects and the HoloOASIS.Desktop UnitTests;
    - IntegrationTests for Civic, Reclaim and Subquery.
  - Every non-Live test passes. Live tests call `Assert.Fail` when their key is missing; they never skip.
  - Provider bugs the tests exposed and fixed (each one reported failure as success):
    - Espresso and Gelato never marked themselves activated, and swallowed load, search and save errors.
    - Reservoir, Tenderly, Dune and MoralisStreams `ImportAsync` ignored failed saves.
    - Biconomy, EAS and Pimlico NearMe returned empty successes. Biconomy's sync `LoadAllHolons` passed its arguments in
      the wrong order.
    - EAS activation sent a GET that the GraphQL endpoint rejects with 400.
    - Pimlico had no API key setting; it now checks `eth_chainId` against the configured chain.
  - Open, each needs a real key to confirm (keys are in HARNESS-PROVIDER-ACCOUNTS-2026-12-01):
    - Subquery: the default project URL returns 404, so the Live activation test fails.
    - Dune: activation calls `echo/test`, which returns 404.
    - Nansen: targets the retired `v1/wallet` API.
    - Moralis Streams: targets `beta/streams`; the current API is `streams/evm`.
  - Holo Edge and Unity integration are already covered by HoloOASIS.IntegrationTests, behind the `HoloEdgeReplicationTests`
    and `HoloUnityTests` build flags.

- 2026-12-05 (later) - Track 5, Warp (Claude). Wired more providers into the matrix:
  - EOSIO (antelope workflow), Web3CoreOASIS (new row in the EVM suite, built as its test harness builds it), AWSOASIS and
    DynamoDBOASIS (new `aws-dynamodb-native-storage.yml` on checksum-pinned DynamoDB Local) and IPFS (its conformance
    test, which runs HyperDrive, had never been compiled in CI).
  - Bitcoin, PlanetScale and OpenSearch: a `# hyperdrive-matrix` marker line, which the matrix script now also reads.
  CI findings and fixes:
  - Zilliz, Fauna, Cloudflare D1, Fly.io and Nile proved all three features, but HyperDrive's soft-deleted rows broke the
    runners' empty-table checks. Each test now purges its HyperDrive rows natively.
  - Upstash and VercelKV removed from local CI: the open-source Upstash proxy does not send the `upstash-sync-token` header
    the provider requires on every write (run 47477527934). Both are now in the hosted-accounts ACTIONS entry.
  - DuckDB is a provider regression: commit e4db412f1b's shared-record-backend rewrite was never kept on the mainline, and
    the old provider's avatar save does not acknowledge. Proposed as its own session (task_0f23b226).
  - Still open: the BigQuery emulator graph write failure (needs the inner cause), Convex (its container never started),
    SOLID, MinIO, Holo Unity and the queued runs.
  - HoloOASIS.Desktop: a push now runs the storage check on the pushed commit and reports a `HoloOASISDesktop` row.
  - TelegramOASIS: its holon store is MongoDB, but it never set its `ProviderType`, so HyperDrive could not route to it.
    It also did not acknowledge saves or deletes. Both are fixed, and `telegram-native-storage.yml` proves the features on
    a local MongoDB.
  - Social providers kept out of the matrix, with reasons from the code:
    - FarcasterOASIS: `SaveHolonAsync` refuses; writes need a registered Farcaster signer.
    - LensOASIS: holon writes refused; they need an EVM wallet signature.
    - StoryProtocolOASIS: holon saves refused; IP assets are registered on-chain through the Story SDK.
    None of the three can receive a replicated holon, so replication and failover do not apply.
  - Hosted-only (track 5 ACTIONS entry): DiscordOASIS (saves post to a Discord channel through the bot API) and PLANOASIS
    (saves POST to the PLAN REST API; there is no local server).

- 2026-12-05 - Track 5 (failover, replication, load balancing) resumed by Warp (Claude) on branch `work/hd-matrix-wiring`.
  Found: the 2 Dec pause commit had overwritten `HYPERDRIVE_FEATURE_MATRIX.md` with an empty table (0 of 0); it is being
  regenerated from the latest runs. New standalone `*-native-storage` workflows so each provider's HYPERDRIVE_MATRIX line
  appears under its own run: PostgreSQL, MongoDB (local replica set, never Atlas), Oracle, Neo4j, DuckDB, MinIO (plus AWS S3,
  Tigris and ThreeFold on the same MinIO, reported `compatible`/`native`), Azure Storage (Azurite), Upstash (plus VercelKV,
  reported `compatible`), Convex (self-hosted backend), SOLID (CI-provisioned Community Solid Server pod; the test reads
  runner-temp secrets only on GitHub Actions, DPAPI elsewhere) and LocalFile/SQLite (each other's peer: the runner's peer is
  now a parameter, SQLite by default). The hosted-emulation workflows (Aura, D1, Deno, Fauna, Fly.io, Netlify, Nile, Zilliz,
  HoloUnity, LanceDB) now also run standalone, and their runners no longer pass a second `verbosity=normal` console logger
  that hid passing-test output. Still to wire (no conformance call yet): Algolia, Azure Cosmos DB, BigQuery, Cloudinary,
  Databricks, Discord, EAS, Farcaster, HoloOASIS.Edge, Lens, LensV2, Loom, MotherDuck, Neo4jOASIS2, Oracle Object Storage,
  PLAN, Pinata, Polybase, Redshift, Snowflake, Story Protocol, Telegram, Xata. EdgeSQLite stays out: it is the Edge sync
  journal, not an `IOASISStorageProvider` (PROVIDER_MATRIX row). Cloudflare KV needs David's account (existing ACTIONS entry).

- 2026-12-02 - Virtual mappings by bounded exact scan (NativeScanQuery) for Weaviate, Meilisearch, Typesense, Milvus, Pinecone and
  BigQuery, each verified on its real server or emulator (runs 46846748515, 46846748517, 46846748342, 46846748408, 46846748354,
  46846748214). Zilliz uses the same code as Milvus; its own hosted acceptance needs a Zilliz account (David). On Development.

- 2026-12-02 - OASISSystemAccountId: boot now discards any configured value and finds the system account by its email, so a
  stale id (Railway carried 40361570-4d60-467a-92f7-213e93698369, matching no record) is never trusted. Every repository DNA copy
  and the STAR ODK templates already hold it empty; the DNA reference and the C# property say so. Railway: set `OASIS.OASISSystemAccountId`
  to an empty string in `OASIS_DNA_JSON` for production, dev and staging (optional; boot ignores it). New hosted Mongo test: avatar
  records removed from the store leave their published change history readable and capture healthy (verified on the next Development CI run).

- 2026-12-02 - Duplicate OASIS SYSTEM accounts removed with David's go-ahead, each after a verified JSON backup kept outside the repo:
  production had 126 (kept 1, deleted 125 plus their 125 avatar details), dev had 5,619 (kept 1, deleted 5,618 plus 5,614 details), staging
  had 1 (nothing to do). Cause: every service boot that found no single account registered another with a random id; the
  boot now registers none while several match, and uses an email-derived id otherwise. The kept record is the oldest valid active one
  (no record had the derived id; boot finds it by email). HyperDrive capture and sync rows that mention deleted ids
  (146 each in production) were left untouched. Sandbox cleanup now skips providers that are unavailable on its node
  (Neo4j listed 15 times per sweep on production). WEB6 pricing catalogue reads work outside HyperDrive V2 (read from
  the default provider); a priced request on dev is still to be verified after this deploys.

- 2026-12-01 - ChromaOASIS supports virtual holon mappings (equality and numeric order; not-equal refused), verified on a real
  Chroma server (run 46724890450). On Development; not yet verified on dev.

- 2026-12-01 - InfluxDBOASIS supports virtual holon mappings, verified on a real InfluxDB (run 46713323774). On Development; not yet verified on dev.

- 2026-12-01 - QuestDBOASIS supports virtual holon mappings, verified on a real QuestDB (run 46701619146). On Development; not yet verified on dev.

- 2026-12-01 - MCP Server build: osx-arm64 is now cross-published from Linux with a signature check (run 46698779609),
  removing the macOS arm64 runner that GitHub often never assigned. That binary is no longer smoke-tested; the other
  four platforms still are.

- 2026-12-01 - CassandraOASIS and ScyllaDBOASIS support virtual holon mappings, verified on real clusters (run
  46695782887). On Development; not yet verified on dev.

- 2026-12-01 - QdrantOASIS supports virtual holon mappings, verified on a real Qdrant server (run 46691004933). On Development; not yet verified on dev.

- 2026-12-01 - ElasticsearchOASIS and OpenSearchOASIS support virtual holon mappings, verified on real servers (run
  46684674341). On Development; not yet verified on dev.

- 2026-12-01 - SolrOASIS supports virtual holon mappings, verified on a real Solr server (run 46677677503). On Development; not yet verified on dev.

- 2026-12-01 - PouchDBOASIS supports virtual holon mappings through the CouchDB reader (runs 46668943568 and CouchDB
  46668998819). PouchDB Server reads the PCRE anchors as letters, so the reader writes JavaScript regex for it. This
  replaces the earlier note that PouchDB was not landed. Not yet verified on dev.

- 2026-12-01 - PocketBaseOASIS (run 46662355711) and ArcadeDBOASIS (run 46664016907) now support virtual holon mappings,
  verified on real servers. Not yet verified on dev. PouchDB delegation to the CouchDB query failed on pouchdb-server
  (run 46666047184: the match returned nothing) and is not landed.

- 2026-12-01 - PgVectorOASIS now supports virtual holon mappings through the PostgreSQL reader (real pgvector run
  46660510299). Not yet verified on dev. Next: PocketBase virtual mappings.

- 2026-12-01 - The IPFS replication status test now publishes a catalogue before binding to it (branch run 46656129878,
  integration 6/6). The Firestore one was already running (run 46652569236, integration 202/202); both engine jobs now
  name it in their report.

- 2026-12-01 - Real-engine CI is green for Firestore (run 46650009114: integration 201/201, CQL 1/1, Mongo federation 1/1,
  outage 2/2, unit 482/482) and IPFS (run 46650009016: unit 234/234, integration 5/5, catalogue 2/2, restart and
  two-process journeys 5/5); Supabase was already green. Both now run on Development. Not covered in CI: hand-prepared
  fixture tools and the Google public-data demos. SurrealDB text guards now work on SurrealDB 2 and 3 (run 46651839163).

- 2026-12-01 - land: SurrealDB virtual queries (run 46627924494). Edge Runtime validation passes again with the idle-sleep
  test moved out of the release gate (run 46608580024).

- 2026-12-01 - land: Edge store close waits for running operations (fixes the edge.db cleanup flake); background
  replication no longer starts on-demand sidecars (IPFS) or keeps retrying an unavailable store (Neo4j), warning once;
  the system account id is derived from its email so repeated boot registrations address one record. Local tests: Edge
  store 32, Edge runtime 71, replication barrier 1, identity 1. Not yet verified on dev. Existing duplicate system
  accounts in the dev database still need removing.

## 2026-12-01 - Railway DNA size: DONE for dev; staging waits for the release

Trimmed `OASIS_DNA_JSON` applied to dev WEB4-WEB10 (about 25,000 characters; WEB4 27,205). Dev WEB4 and WEB8 boot on it and
sleep and wake. WEB4 still logs IPFS (127.0.0.1:5001 refused) and Neo4j (host not found) activation errors, as it did
before the trim. Staging runs master, where list settings are still appended on load, so trimming waits for the release;
staging is about 26,000 characters, under the limit. The idle-sleep MongoDB test now runs in its own workflow (run
46606325059): as a skipped test it had been failing "Edge Runtime validation".

## 2026-12-01 - DNA trim tool, and list settings were duplicated on load

`Tools/OasisDnaTrim` shrinks the Railway DNA to fit the limit (dev WEB5 30,861 to 25,012, WEB4 33,046 to 27,205
characters, same loaded settings). Not applied to any environment yet. Building it showed that
`UsageVisibility.DefaultWarningPercents`, `ONET.BootstrapServers` and `Web6.OpenServ.AvailableModels` were appended to
their defaults on load, duplicating entries; they are now replaced.

## 2026-12-01 - OPEN: Railway DNA is at the variable size limit (replaces the correction below)

Railway's API rejects `OASIS_DNA_JSON` above 32,768 characters ("exceeds maximum length of 32768", seen by the Tech Lead
session on 1 December; it saved only after minifying). Dev WEB4 holds 33,046 characters from before, but no tool can write
a value that large again, so the next setting added there can fail to save. Plan (not started): keep in the environment
copy only what differs from the typed C# defaults, with a script that produces it and proves it loads to the same
settings; splitting the value across several variables is the second choice, as the entrypoint must reassemble it.

## 2026-12-01 - CORRECTION: Railway DNA size is not capped at 32,768

Dev WEB4 `OASIS_DNA_JSON` is already 33,046 characters (35,015 bytes) and is saved and running, so the 32,768 limit
reported earlier does not apply to what Railway stores. The 32,767 limit that does bite is the Windows command line, when
the value is set with the Railway CLI from Windows (use the API or dashboard). No trimming work is needed for Railway.

- 2026-12-01 - land: Supabase virtual queries (run 46589397462) and the WEB6 usage protocol repair (run 46589774051, the
  suite passes again; the failures were outdated tests). Open for the WEB6 pricing owner: published pricing is only
  readable under HyperDrive V2, and dev WEB6 DNA has no HyperDriveMode (not checked live).

- 2026-12-01 - land: ArangoDB (run 46583292526) and Turso (run 46583840591) virtual queries.

- 2026-12-01 - land: Couchbase virtual queries (run 46581828758). Idle sleep verified on dev WEB8: after 5 idle minutes it
  logged "pausing background work", and a request woke it (HTTP 200 in 1.1 s) with no MongoDB errors logged. Not yet
  verified: a database-backed request after waking, and Railway itself putting the service to sleep.

## 2026-12-01 - OPEN: Railway DNA is close to the variable size limit

`OASIS_DNA_JSON` is about 30.9K characters against Railway's 32,768 limit, and every new setting adds to it. Past the limit
the variable cannot be saved. Recommended plan (not started): keep in the environment copy only what differs from the typed
C# defaults, with a script that produces and checks the trimmed JSON; splitting it across several variables is the second
choice because the entrypoint would have to reassemble it. Also: idle sleep set on dev and staging WEB4-WEB10.


- 2026-11-30 - land: WEB8 dev boot fix, idle sleep, DynamoDB and Oracle virtual queries. WEB8: SQLite creates its folder
  and an ambiguous system account is no longer registered again. Idle sleep: `ONODE.HostProfile.IdleSleep` (off by
  default) pauses workers and closes MongoDB connections; unit tests include a real local MongoDB; WEB6-WEB10 build.
  Not yet verified on Railway. Virtual queries: DynamoDB run 46559968922, Oracle run 46575632556.
  Usage protocol: scheduled-run test fixed; the suite is still being repaired.

## 2026-11-30 - Virtual mapping queries for MySQL/MariaDB and CouchDB

A saved connection can now back a virtual mapping on PlanetScaleOASIS (MySQL 8.4 and MariaDB 11.4, run 46555391331) and
CouchDBOASIS (CouchDB 3.5.1, run 46555641020): predicates run at the source before the key-ordered limit, with import
identity. CouchDB refuses string-length and date predicates. SQL Server and ClickHouse already had this. No DNA change.

## 2026-11-30 - Native data import for Couchbase

Couchbase reads collections over the query service (eight consecutive runs from 46544020266, Community 7.6.2). Limit: an
index-free scan of a collection created moments earlier can return only some documents (seen once in six early runs);
documented. No DNA change.

## 2026-11-30 - Native data import for Oracle, RavenDB, BigQuery, QuestDB and Litestream

Oracle (run 46536646154, Oracle Database Free 23), RavenDB (run 46536524234, unsecured server: client certificates not
exercised), BigQuery (run 46538156452, bigquery-emulator, not Google), QuestDB (run 46538778677) and Litestream's restored
SQLite file through the SQLite reader (run 46539966748). No DNA change.

## 2026-11-30 - Native data import for pgvector and Vercel KV; SQLite and TON unit tests repaired

pgvector uses the PostgreSQL reader (real pgvector) and Vercel KV the Upstash reader (an Upstash-compatible proxy, not
Vercel), run 46534761995; PgVectorOASIS now references Npgsql 9.0.3. SQLite 229/229 and TON 61 pass (7 skipped): a
database provider no longer generates wallet keys, so the SQLite test checks a stored secret stays encrypted. No DNA
change.

## 2026-11-30 - Provider unit test projects repaired; four providers named

A local sweep of provider unit test projects (CI runs none of them) found projects that no longer built or described
removed behaviour; they now pass. Databricks, Redshift, Snowflake and Xata never set ProviderName or ProviderDescription:
fixed. Still failing: SQLite (5) and TON (2) handed to the COSMIC session; Cosmos, Hashgraph, NEAR, Polkadot, IPFS,
Neo4j (2), Web3Core and AWS native tests need external SDK packages or live nodes. PLANOASIS is declared in the
BlockStackOASIS namespace (left as is: renaming a public type breaks callers). No DNA change.

## 2026-11-30 - Native data import for Pinecone

PineconeOASIS reads a serverless index's namespaces and vector metadata (run 46515622649, Pinecone Local; not Pinecone
itself). No DNA change.

## 2026-11-30 - OPORTAL isolated follow-up

Subscription Admin Analytics returned fresh WEB4 data after an interrupted refresh and tab revisit in run 46520043098. OAPP Map filter run 46517027733 preserved the saved parent and edge; renewal run 46518706892 rendered from the second actual WEB5 read. All three cleanup receipts passed. Hosted acceptance remains open. Windows disk cleanup separately restored observed free space from 11.50 GiB to 37.26 GiB.

## 2026-11-30 - Avatar Search and Karma Ledger renewal

Isolated browser tests passed for the Avatar Search directory-to-conversation handoff (46526425396) and Karma Ledger second-page read (46525905498) with real token renewal. [Evidence](OPORTAL_DIRECTORY_AND_KARMA_RENEWAL_2026-11-30.md). Hosted verification remains open.

## 2026-12-01 - OPORTAL roadmap and startup request order

The [OPORTAL roadmap](OPORTAL_ROADMAP.md) consolidates the release-facing work. Isolated browser run 46556967910 verified that the Eggs deep-link fragment was requested first, the leaderboard opened through real WEB4 and startup omitted the WEB6 SDK.

## 2026-12-01 - Sign-in while the side menu loads

Isolated run 46554995863 completed real WEB4 sign-in before the held side-menu response was released. The menu and dashboard displayed afterwards. [Evidence](OPORTAL_SIGNIN_MENU_ORDER_2026-12-01.md). Hosted timing remains open.

## 2026-12-01 - Subscription plan readiness

Isolated work verified that the plan tile waits for real WEB4 authentication and shows the current plan from one authorized read (46553972569). [Evidence](OPORTAL_PLAN_READINESS_2026-12-01.md). Hosted verification remains open.

## 2026-12-01 - HyperDrive Overview renewal

Isolated run 46552469515 verified real WEB4 status and metrics responses across renewal, one read each. [Evidence](OPORTAL_HYPERDRIVE_OVERVIEW_RENEWAL_2026-12-01.md). Hosted verification remains open.

## 2026-12-01 - HyperDrive tab links

Isolated run 46549150903 verified My routing and Data storage bookmarks, URL updates and the real WEB4 Overview read. Run 46550124538 verified one exact owned Sync deliveries response through token renewal. [Evidence](OPORTAL_HYPERDRIVE_TAB_LINKS_2026-12-01.md). Hosted verification remains open.

## 2026-12-01 - OAPP Launcher and dependency map links

Isolated browser run 46547434904 verified the exact app both through a direct Launcher permalink and from its dependency map link, with WEB5 readback. Run 46548443353 verified one WEB5 detail response across real token renewal. [Evidence](OPORTAL_LAUNCHER_PERMALINK_2026-12-01.md). Hosted verification remains open.

## 2026-12-01 - Quests, Missions and Eggs tab links

Isolated browser run 46546903677 opened the expected non-default tabs through real WEB4 and WEB5. The Eggs tab also survived reload and browser Back and Forward. [Evidence](OPORTAL_CATALOGUE_TAB_LINKS_2026-12-01.md). Hosted verification remains open.

## 2026-12-01 - My Missions grouped menu

The grouped navigation opened the exact owned WEB5 mission through My Missions and closed normally in the isolated browser run (46544835530). [Evidence](OPORTAL_MY_MISSIONS_MENU_2026-12-01.md). Hosted verification remains open.

## 2026-12-01 - Gifts and subscription renewal

Gifts send passed isolated real WEB4 browser verification across token renewal (46541043145). One native WEB4 usage response populated the subscription summary after renewal (46543102065), and one opt-out survived renewal with persisted disabled state (46542853292). [Evidence](OPORTAL_GIFTS_AND_USAGE_RENEWAL_2026-12-01.md).

## 2026-11-30 - Files, app storage, Global Search and avatar portraits

Isolated browser runs verified exact binary Files upload/download/delete across renewal (46536536006), app storage override and reset with independent WEB4 readback (46536358464), native WEB4/WEB5 Global Search during renewal (46537740380), and one shared Home/My Avatar portrait read (46537371315). [Files and storage evidence](OPORTAL_FILES_AND_APP_STORAGE_2026-11-30.md). [Search and portrait evidence](OPORTAL_SEARCH_AND_PORTRAIT_2026-11-30.md). Hosted verification remains open.

## 2026-11-30 - Provider Migration renewal

Isolated browser run 46534011123 verified one MongoDB-to-SQLite copy across token renewal, exact destination graph readback and normal close. [Evidence](OPORTAL_PROVIDER_MIGRATION_RENEWAL_2026-11-30.md). Hosted copy remains open.

## 2026-11-30 - HyperDrive Storage renewal

Isolated browser run 46534474934 verified one avatar Virtual storage policy, tab revisit during the held save, persisted WEB4 readback after renewal and normal closure. Hosted policy verification remains open.

## 2026-11-30 - HyperDrive settings renewal

Isolated browser run 46529929822 verified one avatar-level preference saved, read back and displayed after token renewal. [Evidence](OPORTAL_HYPERDRIVE_PREFERENCES_RENEWAL_2026-11-30.md). Hosted and global routing acceptance remain open.

## 2026-11-30 - Checkout recovery renewal

Isolated browser run 46530811894 retained the original pending checkout and displayed the provider-unavailable response after renewal, with one reconciliation and no replacement payment. [Evidence](OPORTAL_BILLING_RENEWAL_2026-11-30.md). Hosted paid verification remains open.

## 2026-11-30 - Manage billing renewal

Isolated browser run 46527314849 showed the real WEB4 503 notice after token renewal with one POST and no redirect. [Evidence](OPORTAL_BILLING_RENEWAL_2026-11-30.md). Hosted Stripe remains open.

## 2026-11-30 - Subscription retry fixes

OPORTAL dev 0bc73ec8 reloads an administrator tab when revisited after a failed refresh. The focused Analytics check failed on the preceding revision and passed on the fix. OPORTAL dev d53d6c18 preserves the overage request ID and month on retry after token renewal. The focused billing handler check contacted no payment provider. Browser acceptance for the overage retry and hosted paid billing remain open.

## 2026-11-30 - OAPP Map

Isolated browser run 46513782124 rendered the exact owned OAPP and its saved WEB5 child with their edge, then closed the map. [Evidence](OPORTAL_OAPP_MAP_2026-11-30.md). Keyboard activation passed in isolated run 46515813149. Hosted acceptance remains open.

## 2026-11-30 - Native data import for Upstash and Tigris

Upstash reads over its REST API (run 46509971614, through the serverless-redis-http proxy); Tigris delegates to the shared
S3 reader (run 46510812705, MinIO). Neither service itself has been exercised. No DNA change.

## 2026-11-30 - Social Graph session renewal

Isolated browser run 46511692106 proved one owned contact rendered from the renewed WEB4 read and normal popup closure. Related layout measurements are in [the Social Graph evidence](OPORTAL_SOCIAL_GRAPH_2026-11-30.md).

## 2026-11-30 - Manage billing and Plans pricing error

Isolated WEB4 browser checks passed for the billing unavailable notice without redirect (46507951445) and keyboard navigation from the pricing error to My Subscriptions (46506231276). Hosted Stripe remains open.

## 2026-11-30 - Free activation after renewal

Isolated browser run 46502374413 verified one Free activation, real session renewal, saved active-plan readback, confirmation and return to Home. Exact runtime and all owned cleanup confirmed in artifact 15420770273.

## 2026-11-30 - Native data import for ArcadeDB

ArcadeDBOASIS reads a caller's ArcadeDB types through the read-only query endpoint (run 46499856595, ArcadeDB 25.10.1).
No DNA change.

## 2026-11-30 - Mission creation and signed-out checkout return

Isolated OPORTAL Missions passed create without optional options, exact detail, Back and Close (46497644307). A protected checkout return resumed with its original identity after Beam In (46498672831). Hosted acceptance remains open.

## 2026-11-30 - Native data import for PouchDB Server

PouchDBOASIS shares the CouchDB reader (run 46495502898, pouchdb-server 4.2.0). The CouchDB reader now accepts http only
where private addresses are allowed. No DNA change.

## 2026-11-30 - OPORTAL checkout renewal and populated Quests

Isolated shipping API browser checks passed for checkout renewal (46493634020) and owned Quest creation, exact detail, Back and Close (46493337871). Free activation persisted and showed confirmation after session renewal; dismissal remains open. See [the browser evidence](OPORTAL_FREE_ACTIVATION_2026-11-30.md).

## 2026-11-30 - Native data import for AWS S3, AWSOASIS, Milvus and Zilliz Cloud

The S3 reader moved to the shared S3 base, so AWSS3OASIS has it (run 46488312838, MinIO); AWSOASIS reports itself through
the DynamoDB reader (run 46488839889, DynamoDB Local); Milvus and Zilliz share one REST reader (run 46489371085, real
Milvus). AWS and Zilliz Cloud themselves have not been exercised. No DNA change.

## 2026-11-30 - Native data import for Neon, Nile and Fly.io Postgres

NeonOASIS, NileOASIS and FlyIOOASIS inherit the PostgreSQL reader (run 46482559562, against stock PostgreSQL 17; the
hosted services themselves have not been exercised). No DNA change.

## 2026-11-30 - Native data import for Azure Blob, Cloud Storage and the Redis family

Azure Blob Storage (run 46470400029, Azurite only; the older integration test project no longer repeats items, so it
builds), Google Cloud Storage (run 46472443814, fake-gcs-server only) and Valkey, KeyDB, Dragonfly and Garnet through
the Redis reader (run 46475642779, each real server). Neither cloud service itself has been exercised. No DNA change.

## 2026-11-30 - Native data import for CockroachDB and S3-compatible storage

CockroachDB reads through the PostgreSQL reader after three catalog differences were handled (run 46465576733).
S3-compatible stores are read with the caller's own keys, passed against MinIO (run 46466323070), not yet AWS S3.
No DNA change.

## 2026-11-30 - Native data import for Turso

Reads a caller's database over the libSQL HTTP protocol with SELECT only; passed against libSQL server in CI
(run 46452542413). Not yet tried against hosted Turso. No DNA change.

## 2026-11-30 - Native data import for PocketBase

Reads a caller's collections with a superuser sign-in and GET requests only; passed against PocketBase 0.40.6 in CI
(run 46450790986). No DNA change.

## 2026-11-30 - Native data import for InfluxDB 2

Reads a caller's bucket with read-only Flux queries; each point is identified by its time and tags. Passed against
InfluxDB 2.7 in CI (run 46444515941). No DNA change.

## 2026-11-30 — Holon Diff unsealed status

- [Browser run 46441012499](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46441012499) published one owned WEB5 version, matched the stored ID in the actual WEB4 seal result and displayed Unsealed in Holon Diff. Diagnostic run `46440043328` established that the node with default settings returned Unavailable for the same ID. An ephemeral key enabled verification only in the isolated fixture, with no owner or app switch enabled. Actual sealing and hosted acceptance remain open.

## 2026-11-30 — Required fields and popup cache URLs

- [Holon Designer browser run 46441291975](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46441291975) exported a required custom Guid field in the actual downloaded JSON, kept built-in Id required, and let the user remove the custom field and close. All five cleanup checks passed.
- OPORTAL dev `7b35d8c390fd1bc8f7f8f418da444e1830bbe13c` references fresh markup URLs for Subscription, Subscription Admin, HyperDrive, Chain Explorer and Holon Designer. [Preview deployment 8168916993](https://oportal-nnxanuzu0-oasis-team.vercel.app) served the exact loader script and all five markup files from those URLs. The preview rewrote two unrelated billing-script query strings to their content hashes.


## 2026-11-30 - Native data import for MySQL and MariaDB

PlanetScaleOASIS reads a caller's tables over the MySQL protocol in a read-only session; passed on MySQL 8.4 and
MariaDB 11.4 in CI (run 46440702312). Not yet tried against hosted PlanetScale. No DNA change.

## 2026-11-30 — Karma refresh request count

- OPORTAL dev `3f31e89e9545c7a5c247425ea5f3bad8389ef6ce` prevents overlapping refreshes. Focused checks verified a burst produced one set of three reads and a later refresh remained available. [Vercel Preview](https://oportal-g6mjlw0tp-oasis-team.vercel.app) deployment `8168671107` served matching script bytes. Hosted timing remains open.

## 2026-11-30 — Active billing action and free-plan route

- OPORTAL dev `deec17b6610ad96193c00fbbb9909f2e614ab25f` scopes pending checkout and billing redirects to the originating portal session. Free activation now confirms the plan after the portal changes to My Subscription. The privacy suite at `9404f4e0a228db2278620a9dc18a931ace752b2f` passed same-token session replacement for both redirects and the free activation route change. [Vercel Preview](https://oportal-dtf5gk7v2-oasis-team.vercel.app) deployment `8168593046` served the exact changed script. Hosted Stripe and real free-plan confirmation UI remain open.

## 2026-11-30 — Account deletion requirements

- [Isolated browser run 46437726121](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46437726121) verified the read-only assessment through real isolated WEB4 in OPORTAL Security. The eligible owned fixture reported no billing or ownership requirements. The browser observed no account or billing writes and closed normally. All five cleanup flags passed. Hosted review and permanent account deletion remain open.

## 2026-11-30 — Subscription catalogue retry and OAPP Launcher reads

- OPORTAL dev `0282e6304b38485842620916ed3523043fcf0c51` uses the existing Plans retry control for an empty catalogue. The targeted regression loaded an empty result, clicked Retry and rendered an available plan. [Vercel Preview](https://oportal-7w46jn3ou-oasis-team.vercel.app) deployment `8168249680` served the matching script. The isolated WEB4 image has no Stripe catalogue and already has a real 503 error-path receipt. Recovery from an empty hosted catalogue and the paid lifecycle remain open.
- OPORTAL dev `42b2799484035f788525575e3440fb727de2082f` coalesces repeated Launcher reads for the same selection. Focused checks confirmed one pending request for repeated Refresh clicks, a new details request for a new selection and explicit retry on failure. [Published target browser run 46436642852](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46436642852) passed against real WEB5. It published one owned OAPP, read the persisted HTTP target by STARNET ID, loaded that controlled target in a separate browser tab without an opener and closed both views. WEB5 exited normally and all owned cleanup checks passed. Hosted execution and device verification remain open.

## 2026-11-30 — Binary Files browser acceptance

- [Isolated browser run 46435568875](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46435568875) verified the empty-file guard before dispatch, an owned octet-stream upload and download with exact filename and bytes, delete, an empty list and normal close. WEB4 and MongoDB were real isolated fixtures. All five cleanup checks passed. Large-file behavior and hosted acceptance remain open.

## 2026-11-30 — Older Chain Explorer activity

- [Isolated browser run 46434032211](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46434032211) wrote 51 owned records through WEB4 and verified that OPORTAL loaded the first 50, requested offset 50 on demand, filtered the oldest record into view and closed. Portal `90bc0842f7be6cc5893e6f71c896593937e89ace`, verifier `7201235aab9e8bcf606e7cac854347317a198118`. All five cleanup checks passed. Hosted acceptance remains open.


## 2026-11-30 - Native data import for Firebase and Supabase; chain provider unit tests repaired

Both read a caller's project with GET only and passed in CI: Firebase Realtime Database against its emulator (run
46429455522, Cloud Firestore not covered) and Supabase against PostgREST over PostgreSQL (run 46430838090, not a hosted
project). The Optimism, Scroll, Base, Avalanche, Linea and Fantom unit test projects no longer compiled against their
providers; each now checks identity and honest activation failure offline (2/2 each, local).

## 2026-11-30 — Standalone password reset recovery link

- OPORTAL dev `5a839c385ca13bedc8b9b4c38b291390044f0a02` keeps submission disabled when the token is missing and links directly to Forgot Password. [Vercel Preview](https://oportal-p92wo5szn-oasis-team.vercel.app/reset-password.html) deployment `8167632091` served the exact changed page and the existing `/forgot` rewrite and form. [Expired-link browser run 46432900418](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46432900418) passed on real isolated WEB4. It rejected the expired link, confirmed the original password still worked and opened Forgot Password. Hosted email and remaining invalid-link cases stay open.

## 2026-11-30 — Subscription Admin read retries

- OPORTAL dev `ba6bf6b045510f083f311056357946c8035481ac` offers a retry for failed reads in the active admin tab. Pagination regression `4222292e5e39277f7c7a2e33a5b1b328ea214df3` retained accepted rows, retried the exact continuation and suppressed a retained callback after close. [Vercel Preview](https://oportal-17l867z78-oasis-team.vercel.app) deployment `8167030818` served matching JavaScript and HTML. The first browser run `46428809738` bypassed the isolated proxy on retry and received a hosted 401. The [corrected isolated WEB4 browser check](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46429424803) passed: ordinary access was denied, the Wizard retried one interrupted invoice GET, rendered the real result and closed. All five cleanup flags passed in artifact `15385216244`. Hosted admin verification remains open.

## 2026-11-30 — Checkout confirmation account isolation

- OPORTAL dev `9933a2979a3c2754337430f7c681073acfe8a48b` keeps confirmation scoped to the active session, including replacement events that preserve the token string. The existing privacy suite at `aa49eb37d108c6c60290fb3d6f0849d2d9fee4b4` passed both the stale-response case and the current-session subscription readback. [Vercel Preview](https://oportal-oeogwltoc-oasis-team.vercel.app) deployment `8166964680` served the exact JavaScript (SHA-256 `e98b5e25dce4416bfc6ab238acd7ce04f8061219841a0ed32f3d599d17941274`). Live Stripe lifecycle verification remains open.

## 2026-11-30 — Subscription usage summary account isolation

- OPORTAL dev `ab53fe641c7533d9a535dc3313c5467f700ebb85` invalidates the summary on account transitions and checks the current client and token before displaying usage. The session-privacy regression verified that a late response cannot restore prior usage after sign-out, an account switch during readiness cannot dispatch the old summary read, and a fresh account shows its own totals. Vercel Preview `8166899807` served matching JavaScript bytes, SHA-256 `c15b3ed86e7bd932d430fb285fa2dcb44956695c4c7f0ab6544e3d1d4e64350e`. Authenticated hosted verification remains open.

## 2026-11-30 — Populated Sync Delivery History

- [Isolated OPORTAL browser run 46426378557](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46426378557) verified completed Upsert and Delete entries in order, with their state and attempts, through real WEB4 and owned MongoDB. It excluded a completed entry for a different avatar and verified the dedicated Refresh and Close controls. The fixture paused its worker. Artifact `15381082533` recorded all five cleanup checks passing. Hosted acceptance remains open.

## 2026-11-30 — Subscription and HyperDrive tab accessibility

- OPORTAL dev `38b50e54f506002491c39dfcd535c86cd5bc6013` and `6798cb676e295e1850f30a49b6ed29a745f3c69c` add selected-tab semantics and manual keyboard activation in HyperDrive and Subscription. Direct checks exercised arrow wrapping, Home and End, selection and focus restoration. Arrow navigation left the active panel and requests alone. Activating Orders emitted its route event and started one load. Vercel Preview `8166799416` served all four JavaScript and HTML assets with SHA-256 hashes identical to the committed bytes. Authenticated hosted keyboard and screen-reader verification remain open. [Vercel Preview](https://oportal-44zm3odcj-oasis-team.vercel.app)

## 2026-11-30 — My Subscription schedule

- [Isolated OPORTAL browser run 46423812923](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46423812923) verified the renewal date and scheduled end in My Subscription against the same owned WEB4 subscription in both states. Manage billing remained visible. The run did not open the billing provider or charge a payment method. Artifact `15380525987` records successful owned cleanup. Hosted paid lifecycle acceptance remains open.


## 2026-11-30 - Native data import for Cassandra and ScyllaDB

One shared reader over a supplied connection; both passed against real servers in CI (run 46424024178). Node addresses the
cluster reports are translated back to the checked host. No DNA change.

## 2026-11-30 — OPORTAL startup order and recovery-code acceptance

- Portal `1263cf759c1dc06cc28f405c1592b73eb914a78d` starts 7 fragment requests before sign-in readiness instead of 21. [Isolated browser run 46420567725](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46420567725) measured 441 ms to sign-in readiness and 659 ms to all components, with 0 of 39 feature requests before sign-in readiness. Real WEB4 sign-in opened the protected Orders tab. Vercel Preview `8165942750` served the matching asset. Cleanup passed. This is one isolated timing observation; hosted latency and the speedup size remain open.
- [MFA recovery-code browser run 46419428676](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46419428676) used a real owned WEB4 account. One code was consumed, the count fell by one, a fresh challenge refused reuse and the portal cleared the sign-in credential entry. Artifact `15377029447`; all five cleanup checks passed. Hosted MFA remains open.
- [Personal Usage warnings passed in 46421724965](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46421724965), artifact `15379017920`. One acknowledged save persisted the exact thresholds and preferences. A fresh reload independently read and displayed them. Email stayed off and owned cleanup passed.
- [No-charge billing passed in 46421487985](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46421487985), artifact `15380350189`. Real WEB4 found no charges. Usage displayed that result and no statement was created. Stripe was unavailable and owned cleanup passed.
- OPORTAL dev `a9a1bd6d75a6c2748976dcef66f9b6cc9e70f8a7` scopes service-worker updates to OPORTAL caches and excludes API, authenticated and private responses from storage. Focused checks passed. Vercel Preview `8166234778` served matching worker bytes (SHA-256 `afb35bd433589dcfa65ebb65c7904449f6e2465ed89aabcf18b7d5abe2485b8a`). [Installed Chrome qualification 46423322547](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46423322547) passed. Unrelated caches survived; API and private responses stayed out of the cache; known assets and exact portal HTML were served with the test origin unreachable. Browser outputs were removed. Device and hosted authenticated acceptance remain open.

## 2026-11-30 — Isolated OPORTAL billing and Fastly registry update

Usage opt-out persisted through WEB4 even with pricing unavailable ([46414700589](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46414700589)). Orders displayed the exact open and credited invoices and kept the invalid-link row visible ([46414689414](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46414689414)). Usage statements kept both rows and retry controls visible and exposed only the valid invoice link ([46417080212](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46417080212)). The OPORTAL dev preview served the matching billing asset bytes for portal `6e57383fdc2d733bc3ec6b172243fd8fba414d6f`. Hosted authenticated and paid Stripe behavior remain open.

Cross-Game Quests passed with two real owned records and only the marked row rendered ([46412476785](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46412476785)). HyperDrive routing-tab Refresh passed on shipping WEB4 ([46410806605](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46410806605)). The shared fixture removes unreachable byte-identical copies of four scenarios while retaining their active definitions.

Fastly's official local Viceroy backend adds one scoped native registry row, increasing the register to 134/163 with 29 eligibility rows. [Existing Fastly CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46383230051/job/141727097620) required 26 async and 26 sync checks plus cleanup. Managed Fastly KV remains open.

## 2026-11-30 - Native data import for DynamoDB

Reads a caller's tables with the keys the caller supplies, never the server's own; passed against DynamoDB Local in CI
(run 46416141995). Not yet tried against real AWS. No DNA change.

## 2026-11-30 — Fastly KV native accepted (local Viceroy)

FastlyOASIS passes the shared core-storage suite 26/26 in both sync and async on Fastly's official local runtime,
Viceroy 0.22.0: [CI 46383230051](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46383230051), source d1afe6d5.
The provider's hosted management API has no local server, so a pinned Fastly Compute app (`ComputeService/`,
@fastly/js-compute 4.4.1) serves the KV store through Fastly's in-Compute KV API; the same package runs on Fastly.
Scoped local-runtime evidence only (Viceroy KV is in memory): managed Fastly KV acceptance stays open. Details:
`FASTLY_KV_NATIVE_2026-11-30.md`. BigQuery stays blocked (the goccy emulator reports no DML row counts).

## 2026-11-30 - Redis import no longer writes to the source; partial batch results for Typesense, Solr and Qdrant

With INFO and CONFIG disabled, the Redis client library wrote a short-lived key on connect to test whether the server
accepts writes, so Redis native import was not read-only. SET and DEL are now unavailable to it. The write-counting test
failed without the fix (run 46395268250) and passed with it (46395435112). Typesense, Solr and Qdrant reported nothing
saved after a partly saved batch and dropped the cause of a failed save; fixed, unit tests pass locally.

## 2026-11-30 - Native data import for PostgreSQL, TimescaleDB, Redis, ArangoDB, Elasticsearch and OpenSearch

Each reads a caller-supplied connection, read-only, and passed against a real server in CI: PostgreSQL and TimescaleDB
(run 46386812840), Redis (46386811180), ArangoDB (46386812368), Elasticsearch and OpenSearch (46386813087). None has a
configured demo store, so no DNA change. Meilisearch native storage also passed on the save fix (46387637749).
Still open: dev deployment check and the import form on the sandbox website.

## 2026-11-30 - Meilisearch save results and stale storage workflows

A failed Meilisearch holon save dropped the cause (including the task to reconcile), and a partly saved batch reported
nothing saved. Both fixed; the 39 unit tests pass locally (11 failed before). Eight native-storage workflows only ran from
an old work branch, four of them copying its files over Development; all now run on Development as it is, and the
Meilisearch, OpenSearch, Solr and Weaviate ones also run their unit tests. A stale Weaviate unit test project that
no longer compiled is repaired. Native Meilisearch run: to be confirmed.

## 2026-11-30 - Fail-over, replication and balancing pass on real MongoDB, SQLite and SQL Server

The three-provider HyperDrive test passed on CI-owned containers (run 46369511709): MongoDB replica set, SQL Server 2022
and SQLite. It had only been runnable on a Windows machine with LocalDB; it now also takes a SQL Server password, and
workflow `hyperdrive-triad.yml` runs it. No shared Atlas, no product code or DNA change. This covers these three
providers only; the same checks for other provider combinations remain open.

## 2026-11-30 - Unmeasured providers rank last in geographic and cost routing

A provider with no measured latency was assumed to be 50 ms, and one with no cost 0.01, so it could beat a measured
provider. Unknown now ranks last; if nothing is measured the choice stays deterministic (Core 0584b22e8c). The test
failed without the fix (run 46345938739) and passed with it (run 46346232207). Selection logic only; no DNA changes.

## 2026-11-30 - Routing uses the provider costs configured in DNA

Selection never read `OASISHyperDriveConfig.CostConfig.ProviderCosts`; only costs set at runtime counted. Configured costs
are now the baseline and a runtime update still wins (Core fa484ed7a2). The test failed without the fix (run 46338765361)
and passed with it (run 46338811815). No configured costs means unchanged behaviour. Dev configures costs, so cost-based
and automatic routing there can now choose differently. No DNA key or value changes. Real-backend routing acceptance stays open.

## 2026-11-29 - Weighted round-robin rotates request/avatar-scoped candidates

Weighted round-robin deleted the rotation counts of candidates that were not on the node-wide load-balance list, so a
request or avatar list always selected the same provider. Fixed in Core ec1e1f1fb6. The new test failed without the fix
(run 46321624405) and passed with it (run 46321761438). This is selection logic only; global routing, failover and
replication acceptance on real backends remain open. No DNA or setting changes.

## 2026-11-29 - Farcaster and Loom no longer advertised as storage

Both were already classified as non-record-stores. Their `ProviderCategory` is now `Social` (Network stays a capability),
so they are no longer offered as storage. Both providers build; 3/3 identity unit tests pass for each, now asserting the
exact category. No native storage credit; the baseline is unchanged. No DNA, deployment or hosted calls.

## 2026-11-29 - Places development composition qualified

Places is qualified on the COSMIC M21 Development composition be8206fa2a. The parent retains fc3fe43345 and pairs Core 4f2fcd877e and WEB6 a942e945a8 with the deployment manifest. Exact WEB4 image build 46275795357 and isolated runtime 46276930844 passed. Signed-in GraphQL and gRPC, anonymous rejection and REST readback succeeded with real Overpass and owned Mongo. Archive 15315969450 verified in RAM (3925 bytes, SHA256 1821e066d132dc9bcd948756faed900334a4f8c2bb19673af02822261e5b3aab). All five cleanup flags passed. The focused tariff matrix passed 3/3 in 46275674385. Prior isolated WEB6 MCP 46275212349 passed all four settled operations. GraphQL POST catalogue metering, public catalogue, Unity/device, and hosted rollout verification remain open. OPORTAL remains 26/26 selected journeys across 45 inventoried surfaces. Native provider matrix remains 133/163.


## 2026-11-29: Exact SQLite temporal metadata

The SQLite metadata codec rollout exposed decimal narrowing in a conditional write receipt, caught by native Q30. SQLite now uses Core's exact metadata reader for standalone payloads and keeps the restricted type binder. [Native temporal retest](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46260399647) passed 3/3 across MongoDB, SQLite and Neo4j. [SQLite restart regression](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46260474274) passed 1/1, including exact decimal, exact integer and nested metadata. Both used owned fixtures; no shared Atlas access or DNA changes.

## 2026-11-29: Search CI contract synchronization

The exact ordinary tariff matrix now lists Search. [Focused CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46259816612) passed 3/3 with zero skips for complete, duplicate and unknown rows. Both WEB6 MCP catalogues reproduce the 511-tool generator output, and the root WEB6 tool reference matches the new Search entry. Both packaged catalogues match the server copies, and the npm dry run includes all required release files. No tarball was created or published; the temporary fixture and cache were removed. No prices or deployment DNA changed.

## 2026-11-29: Nearby place polygon preservation

WEB4 preserves outer and inner rings when projecting nearby place results. The focused offline geometry check passed 1/1 with zero skips. [Scope and evidence](PLACE_VISITS_WEB4_2026-11-29.md). Live catalogue and cross-app attribution remain open.

## 2026-11-29: SQLite canonical holon metadata

Native [CI 46258304181](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46258304181) passed 1/1 with zero skips on the current Core pin. A fresh SQLite provider instance read the exact 64-bit scalar and typed nested metadata after restart. Railway commit statuses reported success for all seven Development services at `9862e2ce0d668ef230ab76a8cef01524c0cf82c1`. This verifies the deployment statuses. Hosted data behavior and place attribution still require separate evidence.

## 2026-11-29 — Data detail clipboard and JSON download accepted

CI46253647827/job141317293517 passes1/1 new DataExport journey using actual OPORTALdev225fed9ef8f3a724572d613790009b4788f0fd7d, shipping API source5a6aa7c5a93c3c7fa5ef28696a7271f81f5809ec/digestsha256:0b01d066be4b55aa5436ea130b73f009691ba0e62ccd51b686b23049688934fa and verifier6f2e1f18f64c6f94feac69ee737fcec2b9177dee. A real owned API record is browsed once; actual browser clipboard matches its ID, actual downloaded JSON exactly matches the loaded API record including Unicode and metadata key case, independent point read confirms creator/record, and Back/normal close clears handlers/buttons/status. No extra record fetch by copy/export. Accepted CRUD/search journeys were not replayed; no image rebuild.

Selected representative cohort25/25 across45source surfaces; provider baseline133/163 and registry133/133 unchanged. Whole OPORTAL, hosted/paid/AI/device and global HyperDrive gates remain open. This is loaded-record download, not a recursive backup. Archive15307196767/4279bytes/SHA256c7fbac0da3aac779685d583ad0adc529f9b59c38f2bb9ed8f45903265b64bbd0 independently verified in RAM. Exact package source/tag/digest/5assemblies verified, API health/auth/browser true, exit0; ordinary cql-api profile does not claim teaching/CQL/hosted acceptance. All owned containers/network/ephemeral DB volumes/process/DNA cleanup true; browser/cache/TLS removal steps pass. No local runtime/build/environment/database/download/result/helper. Five inactive worktrees remain removed; two active protected checkouts, latest30.63GiBfree. Shared Atlas/protected535/543 untouched; owner actions added:none.

## 2026-11-29 — Data search accepted on isolated shipping API

Data search CI46252470358/job141313612082 passes1/1 new journey against shipping image source5a6aa7c5a93c3c7fa5ef28696a7271f81f5809ec, digestsha256:0b01d066be4b55aa5436ea130b73f009691ba0e62ccd51b686b23049688934fa and OPORTALc13efb7240134ad13b06915e13426b2419124177. Real isolated Mongo verifies metadata match, hidden-filter reset, owner isolation, visible counts1/2, incomplete input without a request and actual provider-error propagation without fabricated test data;3search requests. Normal close passes. Selected representative cohort24/24 across45source surfaces; this is not whole-site100%, hosted acceptance, CQL certification or global HyperDrive acceptance. Provider baseline133/163 unchanged.

Actual typed JSON/MCP controls46248588524 pass3/3 with Core.NET10/netstandard2.1 and shipping MCP compilation. Actual physical Search tariff declaration regression46251532378 passes1/1; no pricing or deployed DNA change. The first native invocation selected the wrong image profile; the next uncovered the missing tariff whitelist declaration and stopped at Startup. Both are retained as failures, not counted as accepted. Final qualification uses the existing ordinary cql-api profile; package source/tag/digest and5assemblies verified. No resource-limit workaround, fake provider, hidden error or accepted-suite replay.

Archive15305619492 is4354bytes/SHA256d44a586424080da9f9c49caae26dcedfff1b63aed50c8ee4ef9c707e0e51c5f8; tariff archive15306710366 is290bytes/SHA25689e2091fa4c2773b846db9d2296cc219c0e6172bb7bcee2a2e183e5a07b588c8. Both independently hash-verified entirely in RAM. All owned containers/network/ephemeral DB volumes/process/DNA cleanup true; browser/cache/TLS removed. No local build/runtime/env/database/archive/output. Shared Atlas/protected535/543 untouched; owner actions added:none. Complex group parity in gRPC/GraphQL and hosted/MCP backend acceptance remain open. Prepared Data detail Copy ID/download source is separate and native acceptance remains pending.

Previous dated entries below retain their original pending state.

29 November: authenticated Data search correction in progress on work/gpt-oportal-data-search: current-avatar binding, actual error propagation and async/shallow query acquisition across REST/gRPC/GraphQL. Typed query3/3and Core.NET10/portable/MCP compile46248588524accepted. Native46250743458stopped atStartup: actual physicalSearchtariff missing from Core whitelist, all5cleanup. Core3a0225bdcorrects declaration without price/DNA change; one configuration regression and new exact image/native acceptance pending; no credit or shared Atlas calls. Portal metadata UI fixc13efb7is independently source-verified.

29 November: OPORTALdevc13efb7fixes hidden metadata search filters and aligns exact-value help. Three changed UI request conditions pass; two small temporary source/check files were removed immediately and absence verified. No native search/hosted credit;23/23selected journeys unchanged.

29 November: VercelKV owned HTTP client leak is corrected; CI46245994866passes2/2ownership controls,0skipped and owned cleanup. Source5c6570c4, verified scoped source; hosted/current-running acceptance remains separate; no hosted calls/native credit or accepted suite replay. Baseline133/163.

## 2026-11-29 — D1 soft-delete compatibility verified;133/163 unchanged

Original D1 default soft deletion is restored through the shared lifecycle owner. Native46243576954/sourcefd5103fb passes2sync/async modes: default Guid/key retained tombstones, preserved owner/name, fresh-instance read, deleted child exclusion and explicit permanent purge. SDK native count0/all owned cleanup true. Native baseline133/163 and earlier52source-bound proof are retained without52/legacy-case replay. Hosted/migration/current-runtime/other-interface/global gates remain open; no local output. [Compatibility ledger](D1_SOFT_DELETE_COMPATIBILITY_2026-11-29.md).

## 2026-11-29 — D1 native accepted; baseline133/163

Actual public FromLocalExplorer on unmodified Miniflare4.20260730.0/workerd passes26sync+26async plus2fresh-provider key modes in final coupled CI46241178097/source214e9e94. SDK independent native record count0/public disposal and all owned server/cache/store/build cleanup true. The unchanged legacy-refusal/preservation case is retained from46240324621 without replay. Registry133/133;30storage/specialized rows remain within238tracked projects/non-storage75. Hosted API/authentication/global durability, populated legacy migration, other interfaces/current runtime remain separate.

Shared canonical record/graph/index/version policy replaces duplicated child/serialization/false-empty logic. D1 legacy tables with data are preserved by activation refusal; no hidden empty catalogue or automatic migration. Test-host fixes use the pinned explicit API root and owned request/public disposal before Miniflare's synchronous exit hook. Unsupported sqlite_version diagnostic removed; no alternate query workaround or vendor patch. [Exact source/evidence/resource ledger](CLOUDFLARE_D1_NATIVE_2026-11-29.md).

Development advanced12peer commits to5013a54e/Core7be9563b. All12D1 paths are disjoint; preserve the peer CQL model/scalar/index batch, paired manifest and SDK packaging executable/lock fixes. Core changes affect CQL projection/model code; the sole HolonManager metadata change excludes inverse collections from scalar projection, not this provider's storage/serializer path. Combined shipping STAR API compiler46241800658/sourcee35c30fc passes against Core7be9563b; owned outputs/cache absent and0backend calls. accepted peer/other-provider backend suites are not replayed. No source DNA/deployed settings, shared Atlas calls, local runtime/build/download/env/results or new owner action.

## 2026-11-29 — Netlify runtime native accepted; baseline132/163

Actual public FromRuntime on unmodified official @netlify/blobs11.1.12 BlobsServer passes26sync+26async plus2provider-key modes in CI46238679086/source6eb2976e. Independent native data/metadata files0; server stopped and owned runtime/caches/build outputs removed. Native registry132/132;31storage/specialized rows remain within238tracked projects/non-storage75. This qualifies the explicit uncached runtime transport, not the original API constructor, managed global consistency/durability/IAM, current deployment, other interfaces or global HyperDrive behavior.

The API-prefix defect remains recorded in the original failed46213236778 receipt. Official runtime selection is explicit and requires a platform-provided uncached origin/token; there is no error-driven alternate path, client-side list filtering or patched vendor package. Direct runtime requests avoid the API signing hop, and final disposal closes owned clients. No source DNA setting/deployed config/credential was changed. [Exact evidence and design](NETLIFY_RUNTIME_TRANSPORT_2026-11-29.md). Accepted other suites were not replayed. Integrated Developmentfbab623d; running deployment acceptance remains separate.

## 2026-11-29 — map/alias SDK inventory corrected; native131/163 unchanged

Current source already implements Google Routes/Places/Geocoding, HERE Routing/Search and configurable MapLibre OSRM/Nominatim clients. Neo4jOASIS2 uses its canonical driver; Lance's pinned official SDK bridge is recognized. Niantic/WRLD report explicit unavailable errors; Holo Desktop stays obsolete. Removed stale October46/47-success-stub/missing-client claims without new native or hosted credit. Source SDK unknown1, current hash-bound missing-adapter negatives0; historical source reviews remain historical.

Exact tracked-byte hashes repaired for10native receipts whose previous hashes match only CRLF expansion; no receipt outcomes changed. Offline inventory46237802263 passed13unaffected checks; corrected source-hash/file-set guard passes46238086974 without replaying those13. Generated source projection preserves prior read-only capability/compatibility roles in structured metadata. Only8scoped matrix rows changed; existing native engine/date limits retained. [Evidence and decisions](MAP_SOURCE_INVENTORY_RECONCILIATION_2026-11-29.md).

OPORTAL docs now131/163 on dev5e499203/mainbe0f391b;23/23selected journeys and45/45source surfaces remain partial acceptance. No local build/download/env/results or shared Atlas operation;5/5inactive worktrees removed, last34.56GiBfree. Native/global/hosted/other-interface gates remain open.

## 2026-11-29 — Nile native accepted; baseline131/163

Actual public constructor on official Nile image83735c90 passes26sync+26async plus2Nile-key modes in CI46234560520/sourceb16869c2. Independent tenant-relation/product identity and all three raw native tables0 verified; owned container/volumes/image-if-new/cache/fixture/build outputs removed. Ordinary suite1218ms sync/2214ms async includes normal storage/key work, not hosted latency. Native registry131/131;32storage/specialized rows remain within238tracked projects/non-storage75. This verified source batch follows the30minute cadence; deployed/running revision is tracked separately, with no hosted/global/full-interface certification.

Two real protocol causes are fixed at one connection boundary: unsupported catalogue discovery and pooled-session reset(SQLState0A000). Nile uses builtin type loading and clean fresh sessions; Serializable transactions remain unchanged. All12PostgreSQL acquisitions use one protected factory whose default behavior is unchanged for other providers. No error-driven alternate transport, skipped reset on reused sessions, weaker isolation, DNA/deployed setting/shared Atlas/535/543/worker change or new owner action. Earlier failed and successful diagnostic receipts are retained; accepted other backends were not replayed. [Native receipt](NativeEvidence/nileoasis-native-2026-11-29.json), [diagnostic decisions](NILE_PROTOCOL_DIAGNOSIS_2026-11-29.md).

Disk cleanup remains5/5removed old worktrees after integration/preservation, latest34.87GiBfree with only2active checkouts; no local runtime/SDK/env/build/database/results created. OPORTAL23/23selected journeys/45source surfaces stays scoped; its dev/main docs and current demo/progress rollups are synchronized. Managed AI/paid/device/public-catalogue/global HyperDrive gates remain open.

## 2026-11-29 — LanceDB embedded accepted; native baseline130/163

Official SDK0.41.0 passes26sync+26async plus2persisted provider-key/fresh-instance modes on actual Lance datasets in CI46230679032. That enclosing job failed obsolete unconfigured cloud examples; both real SDK native cases passed and those examples are removed. Green CI46231538878 adds one real custom-record round trip/type/exact-decimal/empty-table/worker check and14affected ownership controls. Accepted52baseline checks were not replayed. All owned fixture/process/cache/build cleanup true; both small artifacts verified in memory without local files. Registry130/130;33storage/specialized rows still lack native baseline;238tracked projects/non-storage75unchanged. Managed cloud/legacy-table migration/other-interface/current merged-graph/global HyperDrive gates remain separate.

Shared HolonGraphWritePlan no longer drops compatible derived Holon runtime markers/custom fields during save snapshots. Interface-only canonical projection and all capture/publication guards remain. No DNA/shared Atlas/535/543/worker configuration changed. The verified batch preserves peer Development e3b1d13f/Coref282f4fc and its paired manifest;17peer Core changes are in model/migration/index/session files, not the canonical serializer or graph/publication contracts used by this cohort. Current merged-graph deployment is not claimed from frozen receipts. [Native receipt](NativeEvidence/lancedboasis-native-2026-11-29.json), [derived repair](LANCEDB_DERIVED_RECORD_REPAIR_2026-11-29.md).

Netlify remains unaccepted: the official development API loses list-prefix parameters when reconstructing its internal URL. Frozen failure46213236778 is documented without unchanged replay, vendor patch or client-side filtering. The existing hosted action is separate. [Upstream blocker](NETLIFY_NATIVE_SERVER_BLOCKER_2026-11-29.md).

## 2026-11-29 — cleanup complete: 5/5 reviewed old worktrees removed

Development ad8b20fe integrates the verified tracker work and reconciled Miden/WEB4 histories while preserving peer COSMIC Core685be921 and paired pins. Removed docs-hosting, dead, Miden, tracker and WEB4memory checkouts only after source integration/reconciliation; each path and Git registration is absent.894protected files/29,245,391bytes are preserved and verified outside the checkouts. Latest drive free34.97GiB; concurrent cleanup is not credited.8,954ignored compiler files(~2.79GiB) were also removed. All owned temporary helpers are deleted; no local runtime/environment/download/build created. The main COSMIC/CQL checkout and designated HyperDrive task checkout remain protected; the latter has150uncommitted status rows(124already reflected in Development,19different files and7private gitlinks needing separate review). [Final cleanup evidence](WORKTREE_CLEANUP_COMPLETE_2026-11-29.json).

Five changed read-only adapters(Ritual/Bittensor/Blockscout/ENS/Decentraland) pass CI46224020862:5/5provider cases, each5/5capability-v1checks. Earlier accepted seven-chain/native suites were not replayed. Shipping STAR API/provider graph passes CI46224773016and combined-Core CI46225987760(087f8b73),0errors, manifest checks and owned cache/output cleanup. Frozen receipts identify exact sources; this is not a hosted/full-interface acceptance claim. Native129/163and registry129/129remain unchanged; OPORTAL23/23selected journeys and45/45source surfaces remain scoped, not100%complete. Shared Atlas/535/543and DNA settings untouched. No new David actions.

## 2026-11-29 — remaining34rows audited without backend replays

All34family rows lacking native credit are enumerated in [the eligibility audit](REMAINING_PROVIDER_ELIGIBILITY_2026-11-29.json). They include non-record-stores, obsolete/covered/runtime components,2controlled-only targets, the real Nile protocol blocker and unverified product-native/account/record-contract paths. Existing Claude Farcaster/Loom classifications are linked; generic family labels are preserved, so129/163is unchanged rather than inflated. Managed-service owner actions no longer claim Deno/Fauna/Nile lack local engines; PLAN endpoint context corrected from current source. No new owner action/backend call. Global broader-provider/hosted WEB4 gates remain open; accepted routing proofs preserved.

## 2026-11-29 — subscription tariff contract repair in qualification

Development3a2326deployed successfully to all7WEB4–WEB10services; required portable compiler46210869827passes. Subscription CI46210869769passed154ledger checks and1426WEB4application tests(154skipped), then3/445SDK cases failed at a stale27-row assertion: the legitimate explicit14operation registry produces42rows across3providers. Core6ca5ce742569274842e306f401c62421a194906aupdates only the test to pin the exact14operation contract and verify42derived rows while retaining duplicate/unknown rejection. Focused CI46212056512passes3/3failed cases,0skip, including exact-operation/complete/duplicate/unknown assertions; no production pricing/DNA/billing policy change, no native/provider replay. Full-site and global HyperDrive gates remain open.

## 2026-11-29 — Holo Unity accepted; native baseline129/163

Actual portable Unity constructor CI46209140460on68ea2f573235371c2d870a20e094f08cd4460389/Core2d0765b35425210626e05b822b8fc87de568231bpasses26async+26sync plus2provider-key round trips on official Holochain0.7.1 and the verified shipped hApp. Same canonical HoloOASIS identity, not another admitted HyperDrive provider. Artifact15289031582(3415B,SHA256d72c57f8129c90cff93256019ac19a78d48c290bf1948abadc809d9d025e12eb) proves conductor/process teardown, admin port absent and owned native fixture/cache/ignored-output cleanup. No old canonical/Desktop/backend replay or local runtime. Android/player/device/multi-device/other-interface/hosted gates remain separate.

Five Core files now compile for both .NET10andnetstandard2.1: four internal set parameter types are portable, three null guards equivalent, and split-fragment batches keep the same bounded ordered Guid arrays and all access/identity/payload checks. Actual Holo native acceptance is not full current-graph CQL certification. First two failed build receipts and cleanup are retained in the Holo Unity report.

## 2026-11-29 — original missing native receipts70/70 recovered

All70previously documented native successes missing from the registry are now hash-bound to original successful jobs, actual constructors, canonical26-per-mode assertions, source/workflow/log hashes and explicit original cleanup limits. This last group adds16retained receipts; combined pending batch adds19including Eclipse/Telos/SEEDS. No accepted backend rerun or new provider credit. With the newly accepted Unity compatibility row, registry129/129 matches native baseline129/163;34storage/specialized rows still lack native baseline. Tracked projects238(non-storage75) unchanged. Native project rows are historical scoped proofs, not129hosted/all-interface/unique-provider/current-graph certifications. OPORTAL23/23selected journeys and45/45source inventory remain separate from full-site acceptance. No new David action/shared Atlas/535/543/DNA/worker changes.

Updated29November2026UTC. Native project-row baselines are scoped historical receipts, not full hosted/current-graph or all-interface certifications.

| Scope | Done/total |
|---|---|
| Tracked provider projects |238/238|
| Native storage/specialized project rows |129/163|
| Hash-bound native registry |129/129|
| Original missing native receipt recovery |70/70|
| OPORTAL selected new representative journeys |23/23|
| OPORTAL source surfaces inventoried |45/45|

## 2026-11-28 — Zilliz native storage accepted: 128/163

CI46203812436 on 06d09a8db363ab5fefb51f0087e5c992b7dc5e97 passed26async+26sync, plus2actual Zilliz provider-key round trips with no inner Milvus key. Independent native reads: oasis_avatars0, oasis_avatar_details0, oasis_holons0. Artifact15286738494 (2729bytes, SHA256 bb6ac6fedc70910b85341a45c73d969369d7be5fb43239ab14f56fdffe8d25c1). All5owned cleanup assertions true; no local runtime/build/download/output. Hosted Zilliz Cloud/TLS/IAM/retained data and other interfaces remain separate. Canonical Milvus/CQL code untouched. Hash-bound registry96/128; original reconciliation38/70,32missing; no accepted suite reruns. Seven deployment statuses for previous Developmenteef6961382fb were read back successful; that is metadata, not hosted or loaded-DNA acceptance. Shared Atlas calls0, deliveries535/543 untouched, workers/DNA unchanged; no new David action.

## 2026-11-29 — retained native registry51/70 reconciled; no reruns

Thirteen existing product-native successes from CI45535697095 are now hash-bound: CouchbaseOASIS, ClickHouseOASIS, PgVectorOASIS, ChromaOASIS, QuestDBOASIS, ArangoDBOASIS, PouchDBOASIS, InfluxDBOASIS, NATSJetStreamOASIS, NostrOASIS, SurrealDBOASIS, ArcadeDBOASIS, CouchDBOASIS. Both original data rows, real shipping constructors, successful per-provider2/2cases and immutable26-per-mode/fixture cleanup assertions verified;12provider trees unchanged, current-source differences are recorded explicitly. Original physical image/cache/build-output/fixture-absence assertions were not present and are not invented. Registry109/128; original missing-native reconciliation51/70,19missing. Baseline128/163 unchanged by recovery; global/hosted/all-interface gates stay open. No accepted backend reruns, local runtime/download/environment/build/database/results, shared Atlas operations,535/543/worker/DNA changes or new David actions.

## 2026-11-29 — delegated native receipts recovered without replay

Original Eclipse46101901966, Telos46101946563andSEEDS46101275004real-native successes are now hash-bound. Actual constructors,26checks per mode and the delegated identity helper prove avatar save/load/update and holon key round trips carry the outer identity and reject inner Solana/EOSIO keys. Antelope independently verifies empty native tables; original fixture-absence/owned-process cleanup and build/cache limitations are explicit. Recovery54/70, registry112/128,16missing; baseline128/163 unchanged. No native reruns, new owner action, laptop runtime/build/download/env/database/result or shared Atlas/535/543/DNA/worker changes.

## 2026-11-29 — preserve current COSMIC batch and qualify portable compiler

Current peer Rootaf8a6392708354a29aad638ebe52ba5a178e05d8/Coredd87babb938cb470070b65d1776926af097eb062advances native type-fragment/XML mapping across23Core files and the three CQL providers. Merge Core15ee147ff6b0a2c10c225b4a87afb61149290fd0preserves that complete batch plus the5portable API corrections; no overlapping source conflict. Root preparation preserves every peer source/document change and only replaces the paired Core pin. Holo Unity provider/SDK/runtime source still matches native46209140460; that receipt remains frozen. The combined graph gets a compiler-only gate for Core.NET10/Core.netstandard2.1/Unity.netstandard2.1 with0backend calls and0native tests. The permanent compile guard also runs for future Development Core/Holo source changes. No full current-graph CQL/runtime/provider certification inferred.

## 2026-11-29 — combined portable graph compiler accepted

CI46210319022on6cffaeee172cb8d192a4f51fc0c33007faa7dd13/Core15ee147ff6b0a2c10c225b4a87afb61149290fd0successfully emits Core.NET10, Core.netstandard2.1 and Unity.netstandard2.1 binaries while preserving Rootaf8a6392708354a29aad638ebe52ba5a178e05d8/Coredd87babb938cb470070b65d1776926af097eb062. Artifact15289537626(922B,SHA25619f56df52c9562437cd46707f58c894782ecaf5dfd9a76d04ee816860822e62a) verifies0backend calls/0native tests and owned build/cache cleanup. Actual Unity native52/52plus2keys remains the separate frozen46209140460receipt. All70missing old native receipts are recovered without backend replays;129/129registry matches129/163native project-row baselines. No full current-graph CQL/hosted/device/global reliability claim.

## Next work and release boundaries

- Nile official first-party database image, actual constructor: CI46204722388and diagnostic46205454787failed before suite receipt with all owned cleanup verified; Npgsql9.0.3 receives ParseComplete while expecting RowDescriptionMessage. No Nile acceptance or plain-PostgreSQL substitute. Existing hosted-account gate remains separate.
- Eligible providers must complete their scoped acceptance before global HyperDrive automatic failover, replication and load-balancing gates. These global gates remain open.
- OPORTAL paid subscriptions, admitted AI, remote map/tiles/Unity/device, published ONODE lifecycle/peers and per-screen remaining actions/hosted acceptance remain open. Latest portal dev735b4e16 and docs-main5082401e correct stale provider notes; no newer peer product source was found.
- HoloOASIS.Desktop remains obsolete. Aura is a constructor compatibility entry with canonical Neo4j identity, not a separately admitted provider.
- Preserve shared Atlas test standdown and protected535/543. No credential, DNA or worker changes in this batch. No new laptop runtimes or disposable outputs; CI owns all native builds and exact cleanup.

## Evidence and coordination

Read [provider matrix](PROVIDER_MATRIX.md), [release gates](HYPERDRIVE_V2_CURRENT_RELEASE_GATES.md), [full status](LATEST_FULL_STATUS_2026-11-28.json), [engineering ledger](GPT_HYPERDRIVE_LEDGER.md), [cleanup ledger](WORKSPACE_CLEANUP_LEDGER.md) and the single [owner list](../Release%20and%20Status/ACTIONS-FOR-DAVID.md). Claims live only on the claims branch. Current COSMIC claims/status are checked before each provider.

Previous status entries are preserved verbatim in [29November checkpoint](Archive/CURRENT_STATUS_CHECKPOINT_2026-11-29.md), including earlier pending and superseded counts. Do not rerun accepted suites based on historical pending notes.

## Work log 2026-11-29 (provider capability probes)

- Safe, Push Protocol, Proof of Humanity and Holonym pass capability-v1 5/5 (run 46313272806, Development b50b0bfe). Safe and Push default endpoints fixed (old Safe host only redirects; api.push.org certificate names another host).
- Still open from this stream: Connext/Everclear API origin down; Gelato needs David's API key; Galadriel devnet retired; MapLibre needs a maps-specific probe; Akash and Ready Player Me API hosts no longer resolve; Ankr needs a key.

- 2026-11-30: Civic, Self Protocol and Reclaim pass capability-v1 5/5 (run 46339635703). Reclaim could never activate before (403 without a User-Agent).

- 2026-11-30: Provider lifecycle sweep (Development ae5d2795, plus Goldsky/SubQuery 8eef4044): 14 providers can be reactivated after deactivation, and activation now fails on error responses where it reported success. Build-verified; these providers need accounts or user projects for live runs.

OPORTAL positive sealing passed isolated run 46448456154 on candidate 85d41ba799643d18dfaa9cf37343d6912069f531, exact image digest sha256:2b64988aade9e22b5ac981bf78c3d2527697a7f292f05a37242bf0fa4b28023e and portal baf6d1da. The acknowledged Settings opt-in and Data save yielded Verified for the exact owned ID, one signed MongoDB version, zero unsealed versions and no broken link. Receipt 15392571735. Hosted and WEB5 publication evidence remain open.

Global Search keyboard journey passed on OPORTAL dev baf6d1daf442a317440bfbd73e98da28e0094840 against the qualified isolated WEB4 package. Run 46447003014 verified keyboard open, a real directory read and Escape close using the fixed shared handler (receipt 15391104991). The named conversation handoff has a separate browser run and remains open.

Global Search messaging passed isolated browser run 46450880811 on portal 4245287c: real directory ID, exact displayed recipient name, blank composer, zero send requests, normal Close. The hosted WebSocket was explicitly excluded. Receipt 15395050068.

OPORTAL Orders PDF passed isolated run 46455179188 on portal ac6475ea and verifier d290c864. Real WEB4 supplied the stored order. One click downloaded the expected filename and exact 327 bytes from owned HTTPS, and the modal closed. Receipt 15396396419. Checkout recovery fix 6b8ef925 and regression 9368bf35 passed focused checks, and preview 8170920130 served the exact script. Hosted Stripe PDF delivery and lifecycle remain open.

OPORTAL isolated browser: Orders retry 46459343666 recovered the exact WEB4 invoice by keyboard after one interrupted GET, preserved focus and closed normally (15398770296). Security reload 46461230550 recovered the saved sealing and retention preferences after two interrupted reads, issued only GET requests, re-enabled controls and closed (15399605640). Hosted rollout and purge execution remain open.

### 30 November OPORTAL verification

- Isolated test runs 46476603864 (Orders), 46478322683 (My Subscriptions) and 46479067917 (Usage) rendered real WEB4 data after renewing while each first read was held. The disposable account activated Free through the API. Plans-to-Free activation, hosted renewal and paid settlement remain open.
- Isolated Chain Explorer run 46478811728 fetched fresh data after Escape and reopened with three owned records. Child detail run 46471609283 rendered the saved child and passed Back and Close. Hosted coverage remains open.
- WEB4 scheduled retention passed isolated run 46475555413 and integrated in Development 0be6b3af. The stored audit, purged target and preserved live control were verified. Hosted rollout remains open.
- Provider Health dev 54c7c722 passed the focused hidden-tab regression. Preview 8173973622 served the committed script. Real browser background behavior remains open.

### 30 November OPORTAL and hosted-source readback

- Developer Portal keyboard focus passed isolated run 46482697004. The loaded fragment inherited Close focus and Enter returned to the portal.
- The dev preview served the committed avatar-switch fixes for Inventory (14336701), Missions and Quests (e7f50519). Owned WEB5 popup verification remains open.
- Checkout-return token renewal passed its focused regression on OPORTAL dev fd079db2. Preview 8174921510 served the matching asset. Live Stripe checkout and paid activation remain open.
- Successful Railway dev deployments included the WEB4 retention and WEB6 catalogue revisions. Hosted purge behavior and effective pricing activation remain open. No shared data was queried.

### 2 December HyperDrive failover, replication and load balancing matrix (track 5)

- `HyperDriveFeatureConformance` pairs each provider with a real SQLite peer and proves auto replication in both directions, round-robin load balancing and failover. It is wired into 117 native provider tests (report mode; `OASIS_HYPERDRIVE_STRICT=1` makes a failure fail the test).
- First CI result: replication and load balancing passed, failover failed on every provider. Root cause was the runner, not HyperDrive: it simulated an outage with DeActivateProviderAsync and the router reactivates a deactivated provider before routing. It now uses ProviderFaultGate, the product's own fault injection. Failover passed on Cassandra, CockroachDB, Meilisearch, Milvus, Weaviate, Avalanche, BNB Chain, SEEDS, Scuttlebutt and TRON.
- The runner's records broke each workflow's own empty-store and owned-tombstone checks. Fixed by running the features after the test's checks and purging the runner's rows per provider (Redis family, Neon, Firebase, SQL Server, NEAR so far).
- Passing MSTest runs hide console output, so the matrix lines were missing for most passing workflows. Workflows now use detailed verbosity where they name the logger; the matrix script reads the latest dispatched runs (`--dispatched N`).
- Open: re-run the failing workflows (Redis-compatible, Valkey, Neon, Firebase, SQL Server, NEAR, Cosmos, Solana) and the providers that still print no line; hosted Upstash source needs a fresh seed (COSMIC).
- 11:40 update: 35 providers report; 99/105 cells proven. 33 providers pass all three features (Algorand, Aptos, Avalanche, Aztec, BNB Chain, BlockStack, Cardano, Cosmos, Druid, Eclipse, Elasticsearch, Elrond, Flow, Hashgraph, KeyDB, Meilisearch, Memcached, Milvus, Neon, Qdrant, RavenDB, SEEDS, SQL Server, Scuttlebutt, Solana, Starknet, Stellar, TON, TRON, TimescaleDB, Turso, ValKey, Zcash). Open: XRPL reactivation, Firebase routed save through the peer, KeyDB retained keys after the purge.
- 13:30 update: 90 providers report; 266/270 cells proven. Fixed: EVM deploy nonce reuse (failing since 1 Dec; NonceManager), XRPL standalone ledger closing during the features, matrix script now reads the REST runs endpoint (gh run list lagged). Open: Firebase replication into Firebase ("write outcome requires reconciliation"; cause now reported), Solr log line (strict pilot passed), KeyDB retained keys (workflow now lists them).

### 2 December pause (80% weekly usage) and resume point

- Matrix: 273/273 cells for 91 providers, all passing replication, load balancing and failover; track 5 at 279/489 with the 6 earlier MongoDB/IPFS cells.
- Fixed today: Firebase now percent-encodes the RTDB-forbidden characters in object keys (metadata such as COSMIC.SaveOperationId broke replicated writes) and reports rejected-write bodies; Dragonfly runs one proactor thread inside its 1 GiB CI container; EVM deploys use a NonceManager; XRPL keeps closing standalone ledgers during the features; Supabase purges the runner's tombstones.
- Resume here: (1) run `python3 Scripts/Providers/update_hyperdrive_matrix.py --latest` (REST runs endpoint, retries log reads) after the next dispatches; (2) get matrix lines for providers whose conformance tests run only inside ci-cd, native-import or COSMIC qualification workflows (MongoDB, PostgreSQL, Neo4j, Oracle, DuckDB, MinIO/S3, Azure, Cloudflare, Convex, Upstash, SOLID, LanceDB); (3) the hosted Aura, D1, Deno, Fauna, Fly.io, Netlify, Nile, Zilliz and HoloUnity workflows are only callable from the WEB4 full-package qualification; (4) Google Cloud's conformance test needs its retained local fixture; (5) the Supabase engine now prints its matrix line on its next run.
