# Track 4 native import and virtual mapping — Mira (GPT)

The master roadmap on `origin/master` lists **240/240 provider projects** with an exact name match against the provider project files in Development `d69e473b8f`. No provider is excluded from this inventory. The older Phase 2 matrix uses a broader 248-project scan.

| Measure | Done/total | Evidence |
| --- | --- | --- |
| Master provider inventory | 240/240 | Exact provider project name match |
| Caller-supplied native import registration on audited Development baseline | 63/240 | `NativeImportReaders.SupportedTypes` mapped to project names |
| LocalFile and Litestream provider integration checks | 3/3 | Real JSON and SQLite files, zero skipped |
| Audited virtual query source coverage in the verified batch | 80/240 | Direct or derived query interfaces and audited inherited adapters. |
| Cited exclusions | 7/240 | Two Edge runtime components, a provider template, an inference runtime, two map renderers and the retired Defender API. |
| Provider-level real-engine checks in these batches | 28/240 | Passing CI receipts at the provider scope below. Earlier receipts are recorded separately below. |
| Earlier paired engine receipts reconciled | 13/240 | Named engine fixture coverage linked below. |
| Providers with scoped engine evidence recorded | 41/240 | Twenty-eight current-batch receipts and thirteen earlier paired receipts. |
| Caller-supplied native import registration in the verified batch | 77/240 | Adds LocalFile, JetStream, Cloudflare D1, Nostr, Matrix, Deno KV, Ethereum, Memcached, Workers KV, Dapr, Appwrite, Netlify Blobs, Bluesky and Base to the audited baseline. |

- 2026-12-04 — Mira (GPT) claimed LocalFileOASIS in `80524d3c13`. The isolated branch adds native JSON file reading and virtual mapping through the existing provider registry. The claims log records provider-specific virtual mapping work after the three-provider baseline. Existing receipts need reconciliation before publishing a verified total.
- 2026-12-04 — Mira (GPT) confirmed the Track 4 transfer and the restored roadmap on Development. LocalFileOASIS passed 2/2 isolated integration tests, with 0 skipped. The tests cover discovery, stable keys, paging, virtual filtering and projection, duplicate identities, and file-name validation. Hosted acceptance remains open.

- 2026-12-04 — Mira (GPT) recorded LocalFile native CI [47473060411](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47473060411). Development batch `0852b3d72e` and master documentation `a9296e1566` are published.
- 2026-12-04 — Mira (GPT) claimed Azure Cosmos DB acceptance in `88210da87d`. Its existing projection interface inherits the native query contract. The new emulator check exercises filtering, projection, import-key identity and unchanged source data. It runs on the work branch under the CI-first rule.

- 2026-12-04 — Mira (GPT) recorded Litestream native CI [47473060420](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47473060420). Both first-batch providers have passing native CI.
- 2026-12-04 — Mira (GPT) claimed JetStream in `e89a502bf4`. The reader uses stored-message requests with no consumer or acknowledgements. Branch CI verifies published payloads, ordering, stable keys and unchanged stream state. Windows build outputs were removed after each batch. The one worktree and pinned source dependencies are retained for continuing Track 4.

- 2026-12-04 — Mira (GPT) claimed Tigris virtual mapping in `1896c526ca`. Tigris delegates virtual reads to its existing S3 reader. The real S3 protocol fixture verifies the same key and projected field across Tigris, MinIO and AWS S3 adapters. Hosted Tigris acceptance is separate.
- 2026-12-04 — Mira (GPT) reviewed EdgeSQLiteOASIS under `173e3850da`. The project owns Edge Runtime synchronization state and journals. Its internal journal has no application-data import or virtual query obligation. The provider inventory retains its row. [EdgeSQLite package guide](https://github.com/NextGenSoftwareUK/OASIS/blob/0852b3d72efa18aa950cbdf7cb3cdc48474236c9/Providers/Storage/NextGenSoftware.OASIS.API.Providers.EdgeSQLiteOASIS/README.md)

- 2026-12-04 — Mira (GPT) reviewed ProviderNameOASIS under `43bcf56ede`. It supplies a source template for provider authors and has no backing application-data service. [Official repository template documentation](https://github.com/NextGenSoftwareUK/OASIS/blob/0852b3d72efa18aa950cbdf7cb3cdc48474236c9/Providers/Template/NextGenSoftware.OASIS.API.Providers.ProviderNameOASIS/ProviderNameOASIS.cs#L18-L20)

- 2026-12-04 — Mira (GPT) reviewed HoloOASIS.Edge under `f0d71bb2e3`. It implements the Edge domain replication target over Holochain. Application-data import and virtual mappings belong to provider adapters with a general source read interface. [HoloOASIS Edge package guide](https://github.com/NextGenSoftwareUK/OASIS/blob/0852b3d72efa18aa950cbdf7cb3cdc48474236c9/Providers/Network/NextGenSoftware.OASIS.API.Providers.HoloOASIS.Edge/README.md)
- 2026-12-04 — Mira (GPT) verified JetStream branch CI [47473727332](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47473727332) and removed 26 private build output directories after the final local compile. Heavy provider verification uses disposable GitHub Actions runners.

- 2026-12-04 — Mira (GPT) claimed Cloudflare D1 in `8c2b5dcd6f`. The stateless cloud reader uses the existing REST transport. The focused real-engine CI suite uses Cloudflare’s official local Explorer endpoint in a disposable GitHub runner, verifies paging and virtual projection, and requires a cleanup receipt. The Windows project build passed and its outputs were removed. Hosted D1 acceptance is open.

- 2026-12-04 — Mira (GPT) claimed LanceDB in `799cda0427`. Embedded native reads use the first-party SDK without creating the OASIS table. The local OASIS build passed and its build output was removed. The real LanceDB engine runs in branch CI. Managed access is recorded in the existing ACTIONS-FOR-DAVID entry.

- 2026-12-04 — Mira (GPT) claimed focused virtual acceptance for Redis, Valkey, KeyDB, Dragonfly and Garnet in `bcc46f89e8`, `646d82d775`, `6f89aef51a`, `0353b4bbc7`, `bd6a475d3c`. The existing engine matrix verifies provider identity, typed filtering, projection, and zero source writes in each separate real backend.
- 2026-12-04 — Mira (GPT) added WEB4 connection forms and saved virtual source controls in Web4Site `e6973842c0`. The focused client suite passed 2/2 with no skips and the temporary test files were removed. Hosted promotion is coordinated with the verified backend batch.

- 2026-12-04 — Mira (GPT) recorded passing engine CI for [Tigris, AWS S3 and MinIO protocol coverage](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47474441674), [Cloudflare D1 official local transport](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47474774137), and [embedded LanceDB](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47474884393). These receipts cover the native provider paths exercised by each fixture. Hosted acceptance remains open.
- 2026-12-04 — Mira (GPT) claimed the real Kubo verification in `5179358456`. CI `47475274978` checks stable directory-entry keys, virtual projection and original file readback. Redis-family CI `47475131622` is queued.
- 2026-12-04 — Mira (GPT) reviewed IntelOpenVINOOASIS under `d4a9ee3208`. OpenVINO executes inference and its OASIS version adapter exposes runtime metadata. The project has no application-data store to import or virtually map. [OpenVINO runtime guide](https://docs.openvino.ai/2026/openvino-workflow/running-inference/optimize-inference.html)

- 2026-12-04 — Mira (GPT) claimed signed public-note import in `f178f05875`. Nostr reuses the guarded relay read and existing NIP-01 event verification for both import pages and virtual queries. The OASIS project build passed, its build outputs were removed, and the actual relay check runs in GitHub Actions.
- 2026-12-04 — Mira (GPT) updated the WEB4 form branch to `55122ffe51` for Litestream, Tigris and Nostr. The focused form and virtual connection tests passed 2/2; owned scratch files were removed.

- 2026-12-04 — Mira (GPT) corrected a claims publisher that had reused an older file object. Remote claims commit `9883fa206c` restores 18 Track 4 rows and nine concurrent rows from Git history. The repair preserves current rows and validates the remote readback. Future claims validate exactly one addition and zero deletions before pushing.

- 2026-12-04 — Mira (GPT) confirmed the Redis-family matrix passed on Redis, Valkey, KeyDB, Dragonfly and Garnet [47475131622](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47475131622). [Kubo](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47475706053), [Nostr relay](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47475666980) and [arlocal](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47475896504) passed their distinct source checks.
- 2026-12-04 — Mira (GPT) confirmed [Cosmos emulator](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47474774142), [LanceDB worker regression](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47475800226) and [LocalFile owned holon import](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47476250503). The LocalFile journey created, re-imported, and updated the same owned holon.
- 2026-12-04 — Mira (GPT) claimed Matrix room-message import in `6af3935f46`. It uses the guarded HTTPS timeline reader and stable event IDs for native paging and virtual queries. The local OASIS build passed and its generated outputs were removed. Synapse acceptance runs on the work branch in GitHub Actions.

- 2026-12-04 — Mira (GPT) claimed Deno KV in `434ed00259`. It reads strongly consistent application ranges, preserves exact packed keys and value bytes, and exposes typed virtual filters through the shared adapter. The OASIS project built locally and temporary outputs were removed. The real denokv test runs in GitHub Actions.

- 2026-12-04 — Mira (GPT) verified Matrix on Synapse and Deno KV on the standalone denokv engine in GitHub Actions. [Matrix CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47476559090) · [Deno KV CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47477097863)
- 2026-12-04 — Mira (GPT) reviewed MapLibre (claim `84d3f9924d`). The provider renders scenes and calls OSRM and Nominatim for directions and place search. The adapter exposes no application-data persistence surface. [MapLibre GL JS documentation](https://maplibre.org/maplibre-gl-js/docs/)

- 2026-12-04 — Mira (GPT) reconciled 13 earlier provider receipts. Import and virtual query are exercised in the named engine fixtures for pgvector, PocketBase, ArcadeDB, Solr, Elasticsearch, OpenSearch, Qdrant, ScyllaDB, Cassandra, QuestDB, InfluxDB and Chroma. PouchDB uses separate import and virtual-query runs on pouchdb-server. [pgvector](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46660510299) · [PocketBase](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46662355711) · [ArcadeDB](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46664016907) · [PouchDB import](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46668943568) · [PouchDB virtual query](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46668998819) · [Solr](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46677677503) · [Elasticsearch and OpenSearch](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46684674341) · [Qdrant](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46691004933) · [ScyllaDB and Cassandra](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46695782887) · [QuestDB](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46701619146) · [InfluxDB](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46713323774) · [Chroma](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46724890450)

- 2026-12-04 — Mira (GPT) verified finalized Ethereum contract log import and virtual paging on Anvil. Deno KV and Ethereum connection and saved mapping controls passed 2/2 focused tests each on the Web4 feature branch. [Ethereum Anvil CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47477603554) · [Web4 Deno KV](https://github.com/NextGenSoftwareUK/Web4Site/commit/615dd365ca4cfc9637d0e15085438758c74455fb) · [Web4 Ethereum](https://github.com/NextGenSoftwareUK/Web4Site/commit/7bdf8f973af1c9e1b3aa6996e480183a2380afec)
- 2026-12-04 — Mira (GPT) reviewed OpenZeppelinDefenderOASIS (claim `944d73c6b7`). The adapter targets the hosted Defender operations API for relayers, automation and approvals. OpenZeppelin retired that service on July 1, 2026. Its open-source Relayer and Monitor are separate products and the existing adapter has no application record store. [Defender Sunset FAQ](https://www.openzeppelin.com/news/defender-sunset-faq)
- 2026-12-04 — Mira (GPT) reviewed GOMapOASIS (claim `f95581f460`). GO Map renders map tiles from upstream services. OASIS delegates route and place lookups to OSRM and Nominatim. The separate CQL route source observes fixed public teaching routes, so there is no caller-owned store to import or virtually map through GO Map. [GO Map SDK documentation](https://gomap-asset.com/docs/go-map-documentation/documentation/go-map/)

- 2026-12-04 — Mira (GPT) claimed Neo4jOASIS2 in `612e1af06e`. The distinct package inherits the canonical Neo4j provider identity and both native interfaces. The package-specific test seeds dedicated fixture nodes and checks paging and a filtered virtual projection on Neo4j in Actions.
- 2026-12-04 — Mira (GPT) claimed MemcachedOASIS in `2a54bee99d`. Import and virtual queries read caller-supplied cache keys through bounded retrieval and preserve protocol flags and exact bytes. The local provider build passed. The disposable Memcached engine test runs in GitHub Actions. [Protocol documentation](https://docs.memcached.org/protocols/basic/#get)
- 2026-12-04 — Mira (GPT) claimed Cloudflare Workers KV in `6c85b9c9d8`. The adapter reads an explicit application prefix and preserves raw values. The fixture checks pagination and virtual projection against the official workerd Local Explorer. [Cloudflare Local Explorer](https://developers.cloudflare.com/changelog/post/2026-04-13-local-explorer/)
- 2026-12-04 — Mira (GPT) claimed DaprOASIS in `2399dae847`. Native import and the virtual read path use the owning sidecar and an explicit list of state keys. The fixture checks stable key paging and typed projection on daprd with Redis. [State API](https://docs.dapr.io/reference/api/state_api/#get-state)
- 2026-12-05 — Mira (GPT) verified Neo4j V2, Memcached, Cloudflare Workers KV and Dapr in CI. The Neo4j V2 compatibility package uses the canonical Neo4j registry identity. [Neo4j](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47478155800) · [Memcached](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47478661745) · [Cloudflare workerd](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47479160574) · [daprd and Redis](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47479450103)

- 2026-12-05 — Mira (GPT) verified application data reads and virtual projection for Appwrite on self-hosted Appwrite, Netlify Blobs on the official filesystem runtime, Bluesky on the official PDS, and Base on the scoped Anvil chain fixture. [Appwrite](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47480087090) · [Netlify](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47480615929) · [Bluesky](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47481614766) · [Base Anvil job](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47481260695/job/145552512503)

- 2026-12-04 — Mira (GPT) claimed the Ethereum contract-log reader in `69cd6e2aaa`. The reader enforces the supplied chain ID and a finalized block range before reading application logs. The disposable Anvil fixture verifies stable keys, paging and virtual projection.
- 2026-12-04 — Mira (GPT) claimed DruidOASIS in `d3bd52ce54`. The adapter uses a bounded SQL query and requires a unique source key per interval. The fixture ingests application rows on Apache Druid and verifies import paging, typed virtual projection and duplicate-key rejection. [Druid SQL API](https://druid.apache.org/docs/latest/api-reference/sql-api/)
- 2026-12-04 — Mira (GPT) claimed AppwriteOASIS in `32c0cde36e`. The native reader reuses the Appwrite document transport and pages by the service document ID. The fixture provisions a distinct application schema and verifies cursor paging, typed projection and the original document on self-hosted Appwrite. [Appwrite documents API](https://appwrite.io/docs/products/databases/tablesdb/legacy/documents)
- 2026-12-04 — Mira (GPT) claimed NetlifyBlobsOASIS in `3931fafd3e`. Import and virtual mapping use the guarded site-store transport and retain exact original bytes. The focused test runs against the official Netlify filesystem server in Actions, with hosted acceptance tracked separately. [Netlify Blobs](https://docs.netlify.com/build/data-and-storage/netlify-blobs/)
- 2026-12-04 — Mira (GPT) claimed WakuOASIS in `93e15ae272`. Import and virtual reads verify the exact Store v3 message hash and both caller-selected topics. The fixture publishes owned application data between two real Waku peers and checks byte preservation and filtered reads. [Waku Store v3](https://roadmap.logos.co/messaging/roadmap/milestones/2024-store-service-upgrade)
- 2026-12-04 — Mira (GPT) claimed OptimismOASIS (`55365c8bf0`) and BaseOASIS (`f0f9309908`) in separate rows. Each is bound to its published network IDs and uses the shared finalized contract-log reader. Distinct Anvil chain identities verify the application event protocol. [Optimism registry](https://docs.optimism.io/rust/kona/sdk/protocol/registry) · [Base chain IDs](https://docs.base.org/base-chain/api-reference/ethereum-json-rpc-api/eth_chainId)
- 2026-12-04 — Mira (GPT) claimed the December Web4 forms in `23f12b6370`. Focused import definitions and saved mapping selection passed 2/2 for the new provider controls on the feature branch. [Web4 feature commit](https://github.com/NextGenSoftwareUK/Web4Site/commit/19569c2acfcdabf376a780c2614b41e9f0285f58)
- 2026-12-05 — Mira (GPT) claimed BlueSkyOASIS in `6b53ebb612`. The implementation reads caller-selected public PDS collections and preserves native AT URIs and CIDs for virtual mapping. The test publishes application records to the isolated pinned PDS in Actions. [Bluesky API directory](https://docs.bsky.app/docs/advanced-guides/api-directory)
- 2026-12-05 — Mira (GPT) claimed BitcoinOASIS in `634ca46a18`. The reader uses explicit confirmed transaction IDs on an indexed Bitcoin Core node and verifies the selected network. The pinned Core regtest fixture mines application transactions and checks original transaction identity and block projection. [Bitcoin Core RPC](https://bitcoincore.org/en/doc/30.0.0/rpc/rawtransactions/getrawtransaction/)
- 2026-12-05 — Mira (GPT) claimed TablelandOASIS in `a73cb5fe11`. The reader maps uniquely keyed application rows from the validator. The integration fixture creates and reads an owned table on local Tableland and Hardhat. [Tableland validator API](https://docs.tableland.xyz/validator/api)
- 2026-12-05 — Mira (GPT) claimed XRPLOASIS in `c657abcbbb`. The reader verifies native hashes and validated ledger status. The fixture submits standalone payments and checks paging and virtual projection through rippled. [XRP Ledger tx](https://xrpl.org/docs/references/http-websocket-apis/public-api-methods/transaction-methods/tx)
- 2026-12-05 — Mira (GPT) claimed StellarOASIS in `12eaa0b61d`. The reader verifies the Horizon network passphrase and preserves transaction records under their native hashes. [Retrieve a Transaction](https://developers.stellar.org/docs/data/apis/horizon/api-reference/retrieve-a-transaction)
- 2026-12-05 — Mira (GPT) verified the Optimism chain case in the Anvil workflow. [Optimism Anvil](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47481260695/job/145552512533)

- 2026-12-05 — Mira (GPT) verified the five-provider Web4 connection forms and saved mapping selectors in two focused tests, with zero skips. [Web4 feature commit](https://github.com/NextGenSoftwareUK/Web4Site/commit/ff3dac0766ed9e58759fa5c2ef553bccf8a58daf)

- 2026-12-05 — Mira (GPT) claimed NEAROASIS in `7362b6d760`. The reader verifies network, signer and finalized transaction identity. The integration fixture uses two owned contract writes on a pinned NEAR Sandbox. [NEAR transactions](https://docs.near.org/api/rpc/transactions)

- 2026-12-05 — Mira (GPT) verified application import and virtual mapping on Druid, Waku, and Tableland in real-engine CI. Druid and Waku passed after mapping invalid provider data to typed import errors. [Druid](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47482925280) · [Waku](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47482925366) · [Tableland](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47482597509)

- 2026-12-05 — Mira (GPT) claimed AlgoliaOASIS in `8c34c9e614`. The adapter reads owned index records with Algolia native cursors. The real hosted workflow requires the dedicated fixture logged in ACTIONS-FOR-DAVID. [Algolia browse API](https://www.algolia.com/doc/rest-api/search/browse)

- 2026-12-05 — Mira (GPT) verified NEAR and Algolia Web4 connection fields and saved mapping selection in two focused tests. [Web4 feature commit](https://github.com/NextGenSoftwareUK/Web4Site/commit/16b989d2aef0619d91157719eeb905fee304673c)

- 2026-12-05 — Mira (GPT) claimed UrbitOASIS in `be0333e9a3`. The reader authenticates to an explicit Eyre scry and maps the original JSON rows by a chosen unique key. The engine test uses an owned fake ship and exact desk records. [Eyre API](https://docs.urbit.org/urbit-os/kernel/eyre/external-api-ref#scry)

- 2026-12-05 — Mira (GPT) reconciled six earlier scoped native-and-virtual engine results under claim `f790bcf348`. The successful test classes explicitly page native application rows and run filtered virtual queries. Zilliz uses its provider identity against the real Milvus engine, with managed-service acceptance separate. The BigQuery emulator run is recorded as protocol evidence and receives no real-engine credit. [Pinecone Local](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46848299862) · [Milvus and Zilliz](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46848299831) · [Weaviate](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46848299767) · [Meilisearch](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46848300390) · [Typesense](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46848299941) · [BigQuery protocol](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46848299955)

- 2026-12-05 — Mira (GPT) reconciled three earlier scoped results under claim `71a426da52`. Each passing integration test reads owned native records and verifies filtered virtual projection. Azure Blob and Firebase use the vendors’ local emulators, with hosted acceptance separate. [RavenDB](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46851135386) · [Azurite](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46851135449) · [Firebase Realtime Database emulator](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46851135380)

- 2026-12-05 — Mira (GPT) verified the Urbit Web4 Eyre connection form and saved virtual mapping selection in two focused tests. [Web4 feature commit](https://github.com/NextGenSoftwareUK/Web4Site/commit/afe1ebc94e8fb1862183b6f4b494f2e375f1146f)

- 2026-12-05 — Mira (GPT) claimed AptosOASIS in `c16992e1e7`. The adapter reads exact committed user transactions from the specified chain. Local-testnet CI seeds a package publication and initialization. [Aptos REST API](https://aptos.dev/rest-api/operations/get_transaction_by_hash)

- 2026-12-05 — Mira (GPT) verified the Aptos Web4 REST connection fields and saved virtual mapping selection in two focused tests. [Web4 feature commit](https://github.com/NextGenSoftwareUK/Web4Site/commit/07a7ac1d0451709583b80426fcc4dce3629f9545)

- 2026-12-05 — Mira (GPT) verified the earlier ArangoDB and Turso import and virtual mapping checks. Each engine suite passed both tests with zero skips. Turso evidence covers the pinned local libSQL engine. [ArangoDB CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46583292526) · [Turso/libSQL CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46583840591)

- 2026-12-05 — Mira (GPT) verified confirmed Bitcoin Core transactions on disposable regtest. The CI test checked exact transaction identities, paged reads, and virtual projection after mining fixture payments. One test passed with zero skips. [Bitcoin Core CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47483538027)

- 2026-12-05 — Mira (GPT) verified paired import and virtual mapping tests for SurrealDB 2 and 3, Couchbase, DynamoDB Local, Oracle Free, and the PlanetScale reader against MySQL and MariaDB. Each engine execution passed both integration tests with zero skips. Managed AWS and PlanetScale verification remains open. [SurrealDB](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46651839163) · [Couchbase](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46581828758) · [DynamoDB Local](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46559968922) · [Oracle Free](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46575632556) · [MySQL and MariaDB](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46555391331)

- 2026-12-05 — Mira (GPT) claimed SuiOASIS in `adb60f6a83`. The reader uses the current GraphQL API for exact checkpointed transactions on an explicit genesis. The CI test funds two separate recipients through the local faucet. [Sui GraphQL RPC](https://docs.sui.io/develop/accessing-data/graphql/graphql-migration-cookbook)

- 2026-12-05 — Mira (GPT) verified the Sui Web4 GraphQL connection fields and saved virtual mapping selection in two focused tests. [Web4 feature commit](https://github.com/NextGenSoftwareUK/Web4Site/commit/092378bae252ba92007c2f74de02143c3f8c768b)

- 2026-12-05 — Mira (GPT) claimed PinotOASIS in `9ca9d6e891`. The adapter reads native application tables via guarded broker SQL and rejects partial responses. The fixture seeds two original Apache Pinot rows. [Pinot broker response](https://docs.pinot.apache.org/reference/api-reference/query-response-format)

- 2026-12-05 — Mira (GPT) verified Apache Pinot Web4 connection fields and saved virtual mapping selection in two focused tests. [Web4 feature commit](https://github.com/NextGenSoftwareUK/Web4Site/commit/84cf6e2c9bbd66ed05bea67f1bbdd5509670b244)

- 2026-12-05 — Mira (GPT) verified paired import and virtual mapping coverage on CouchDB 3.5.1, SQL Server and ClickHouse. All three focused tests passed with zero skips and call both native record reads and virtual predicates. [CouchDB](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46555641020) · [SQL Server](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46481081291) · [ClickHouse](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46496361732)

- 2026-12-05 — Mira (GPT) claimed TemporalOASIS in `fe27c54631`. The adapter reads the exact event history of an application workflow run. CI uses a real worker and disposable Temporal server. [Temporal workflow API](https://dotnet.temporal.io/api/Temporalio.Client.WorkflowHandle.html)

- 2026-12-05 — Mira (GPT) verified exact finalized NEAR writes on the local sandbox and Stellar Horizon transactions on the standalone quickstart network. Both provider integration tests passed with zero skips. Web4 provider forms were tested separately. [NEAR CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47484333762) · [Stellar CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47485603451)

- 2026-12-05 — Mira (GPT) verified Temporal Web4 history connection fields and saved virtual mapping selection in two focused tests. [Web4 feature commit](https://github.com/NextGenSoftwareUK/Web4Site/commit/19f2b1bcb1021bf24fdc02f937509fceeb067eac)

- 2026-12-05 — Mira (GPT) verified exact committed Aptos transactions on the official CLI local testnet. The test published and initialized a Move package and exercised native paging, virtual projection and wrong-chain refusal with zero skips. [Aptos CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47485726490)

- 2026-12-05 — Mira (GPT) verified PostgreSQL and TimescaleDB import and virtual mapping through their actual engines. Both jobs passed the paired integration test with zero skips, including TimescaleDB hypertable reads. [PostgreSQL and TimescaleDB CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46410216371)

- 2026-12-05 — Mira (GPT) published the verified 87-provider registry and 72 scoped engine receipts to [Development](https://github.com/NextGenSoftwareUK/OASIS/commit/b0eebaba20183459abc4ef50d16826bb9e48f127) and mirrored six documentation files to [master](https://github.com/NextGenSoftwareUK/OASIS/commit/fd56a4c0b14deaa6581fca2fdb9bdabfb5628e4c). All four focused registry and virtual contract tests passed with zero skips. The ledger matched the 240 master provider names exactly, and Railway manifest validation passed.

- 2026-12-05 — Mira (GPT) verified owned Urbit Eyre scry import and virtual mapping on a disposable fake ship with two application records. One real integration test passed with zero skips. The Web4 form tests passed separately. [Urbit CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47485061541) · [Web4 form](https://github.com/NextGenSoftwareUK/Web4Site/commit/afe1ebc94e8fb1862183b6f4b494f2e375f1146f)

- 2026-12-05 — Mira (GPT) verified Apache Pinot application-row import and virtual mapping. The CI fixture ingested two JSON segments into a native Pinot table, then checked their typed projection and stable keys with zero test skips. [Apache Pinot CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47487060577) · [Web4 form](https://github.com/NextGenSoftwareUK/Web4Site/commit/84cf6e2c9bbd66ed05bea67f1bbdd5509670b244)

- 2026-12-05 — Mira (GPT) verified XRP Ledger exact transaction import and typed virtual projection on standalone rippled. The fixture now preserves canonical transaction field casing and reads the validated recipient history. [XRP Ledger CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47487438720)

- 2026-12-05 — Mira (GPT) verified exact Temporal workflow history import and virtual projection on a disposable real server with a registered workflow worker and two application signals. [Temporal CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47487451644)

- 2026-12-05 — Mira (GPT) claimed TRONOASIS in `669d4cb49b`. The reader verifies native transaction hashes and solidified receipts in the caller-selected network. The CI test seeds two signed transfers on an isolated Java-Tron network. [TRON confirmation semantics](https://developers.tron.network/docs/confirmation-semantics)

- 2026-12-05 — Mira (GPT) verified TRON Web4 endpoint, genesis block and saved virtual connection controls in two focused tests. [Web4 feature commit](https://github.com/NextGenSoftwareUK/Web4Site/commit/c8af0effcbfd0b06a078d538799b18dbd379cae2)

- 2026-12-05 — Mira (GPT) claimed MarqoOASIS in `2c3ec89b3c`. The reader fetches exact documents without creating or updating the selected index. CI seeds two typed records on a disposable Marqo engine. [Marqo get document API](https://marqo.pages.dev/latest/reference/api/documents/get-one-document/)

- 2026-12-05 — Mira (GPT) verified that the hosted Fauna service ended on May 30, 2025. The original server is available as open source, and the repository already has a passing local Fauna 6.6.0 storage fixture. Track 4 remains open for self-hosted collection reads and virtual mapping. [Fauna announcement](https://fauna-livid.vercel.app/blog/the-future-of-fauna) · [Official self-hosted source](https://github.com/fauna/faunadb) · [Existing local engine CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46195023225)

- 2026-12-05 — Mira (GPT) claimed FaunaOASIS self-hosted import in `6b8428d5d0`. The reader uses the engine’s native snapshot cursors and exact collection identity. The existing pinned Fauna engine fixture runs the new paired test in CI. [Fauna native pagination](https://docs.faunadb.org/fauna/current/reference/fql-api/set/static-paginate/)

- 2026-12-05 — Mira (GPT) verified the Marqo and Fauna Web4 connection fields and saved virtual mapping controls in two focused tests. [Web4 feature commit](https://github.com/NextGenSoftwareUK/Web4Site/commit/b96949ea7476ded31d5226cc3902ad564c3ba33c)

- 2026-12-05 — Mira (GPT) claimed ConvexOASIS in `78faa4c321`. The reader retains the exact native snapshot across pages and validates original document identities and table scope. CI uses two imported documents from the real self-hosted backend. [Convex streaming export](https://docs.convex.dev/production/integrations/streaming-import-export)

- 2026-12-05 — Mira (GPT) verified the Convex Web4 snapshot fields and saved virtual mapping selection in two focused tests. [Web4 feature commit](https://github.com/NextGenSoftwareUK/Web4Site/commit/83939c0543d120184885194b3b2fd11f8612c9e6)

- 2026-12-05 — Mira (GPT) claimed ScrollOASIS in `7902ce5ea9`. The adapter reads finalized Scroll mainnet logs on chain 534352. The real RPC test pins WETH log identities at block 36311605. [Scroll contract registry](https://docs.scroll.io/en/developers/scroll-contracts/) · [Scroll networks](https://docs.scroll.io/en/developers/)

- 2026-12-05 — Mira (GPT) verified Scroll Web4 finalized log connection fields and saved virtual mapping selection in two focused tests. [Web4 feature commit](https://github.com/NextGenSoftwareUK/Web4Site/commit/d0337b0f14213144ac9e13c0569316fb91e36125)

- 2026-12-05 — Mira (GPT) claimed HashgraphOASIS in `c2f3c68f2b`. The reader pages native account transactions by consensus timestamp and preserves original transaction fields. CI pins an immutable interval on the official Hedera mirror. [Hedera Mirror Node API](https://mainnet-public.mirrornode.hedera.com/api/v1/docs/)

- 2026-12-05 — Mira (GPT) verified Hedera Web4 account and consensus interval fields and saved virtual mapping selection in two focused tests. [Web4 feature commit](https://github.com/NextGenSoftwareUK/Web4Site/commit/698a3a2ba3e98b6f58f139d9eaa9f3a1600eaffd)

- 2026-12-05 — Mira (GPT) claimed LineaOASIS (`b3a18bcf3c`) and PolygonOASIS (`7767c2a0cb`) in separate claim rows. CI pins exact finalized contract events from both real mainnets. The adapter verifies the chain before either import or virtual query. [Linea networks](https://docs.linea.build/network/build/connect) · [Polygon RPC endpoints](https://docs.polygon.technology/pos/reference/rpc-endpoints/)

- 2026-12-05 — Mira (GPT) verified exact solidified TRON transfers on private Java-Tron and Fauna snapshot paging, typed virtual projection and cross-collection cursor rejection on the official self-hosted engine. Both paired tests passed with zero skips. [TRON CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47488933640) · [Fauna CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47489631879)

- 2026-12-05 — Mira (GPT) verified Linea and Polygon PoS Web4 finalized log connection fields and saved virtual mapping selection in two focused tests. [Web4 feature commit](https://github.com/NextGenSoftwareUK/Web4Site/commit/b5baab7356f797de813e01681257a7618c02b1d4)

- 2026-12-05 — Mira (GPT) reviewed ReadyPlayerMeOASIS under claim `28bd7535c6`. Its shipping adapter calls Ready Player Me’s hosted v2 avatar API. Netflix’s counsel records the closure of Ready Player Me services on January 31, 2026. The provider project remains in the inventory with a cited exclusion because the native API it targets has retired. [Official closure statement](https://www.cobalt.legal/news-cases/netflix-acquired-gaming-avatar-maker-ready-player-me/) · [OASIS provider source](https://github.com/NextGenSoftwareUK/OASIS/blob/b0eebaba20183459abc4ef50d16826bb9e48f127/Providers/Maps/NextGenSoftware.OASIS.API.Providers.ReadyPlayerMeOASIS/ReadyPlayerMeOASIS.cs)

| Provider project | Import registered on Development | Virtual query source | Track 4 audit owner |
| --- | --- | --- | --- |
| AWSOASIS | Yes | Inherited | Mira (GPT) |
| AWSS3OASIS | Yes | Inherited | Mira (GPT) |
| AbstractOASIS | Open | Open | Mira (GPT) |
| ActivityPubOASIS | Yes | Declared | Mira (GPT) |
| AkashOASIS | Open | Open | Mira (GPT) |
| AlchemyOASIS | Open | Open | Mira (GPT) |
| AlgoliaOASIS | Work branch | Work branch | Mira (GPT) |
| AlgorandOASIS | Open | Open | Mira (GPT) |
| AnkrOASIS | Open | Open | Mira (GPT) |
| AppwriteOASIS | Yes | Declared | Mira (GPT) |
| AptosOASIS | Work branch | Work branch | Mira (GPT) |
| ArangoDBOASIS | Yes | Declared | Mira (GPT) |
| ArbitrumOASIS | Open | Open | Mira (GPT) |
| ArcadeDBOASIS | Yes | Declared | Mira (GPT) |
| ArweaveOASIS | Yes | Declared | Mira (GPT) |
| AvalancheOASIS | Open | Open | Mira (GPT) |
| AxelarOASIS | Open | Open | Mira (GPT) |
| AztecOASIS | Open | Open | Mira (GPT) |
| AzureCosmosDBOASIS | Yes | Declared | Mira (GPT) |
| AzureStorageOASIS | Yes | Declared | Mira (GPT) |
| BNBChainOASIS | Open | Open | Mira (GPT) |
| BaseOASIS | Yes | Declared | Mira (GPT) |
| BasechainOASIS | Open | Open | Mira (GPT) |
| BerachainOASIS | Open | Open | Mira (GPT) |
| BiconomyOASIS | Open | Open | Mira (GPT) |
| BigQueryOASIS | Yes | Declared | Mira (GPT) |
| BitcoinOASIS | Work branch | Work branch | Mira (GPT) |
| BittensorOASIS | Open | Open | Mira (GPT) |
| BlockStackOASIS | Open | Open | Mira (GPT) |
| BlockscoutOASIS | Open | Open | Mira (GPT) |
| BlueSkyOASIS | Yes | Declared | Mira (GPT) |
| CardanoOASIS | Open | Open | Mira (GPT) |
| CargoOASIS | Open | Open | Mira (GPT) |
| CassandraOASIS | Yes | Declared | Mira (GPT) |
| CelestiaOASIS | Open | Open | Mira (GPT) |
| CeramicOASIS | Open | Open | Mira (GPT) |
| ChainLinkOASIS | Open | Open | Mira (GPT) |
| ChainflipOASIS | Open | Open | Mira (GPT) |
| ChainlinkFunctionsOASIS | Open | Open | Mira (GPT) |
| ChromaOASIS | Yes | Declared | Mira (GPT) |
| CivicOASIS | Open | Open | Mira (GPT) |
| ClickHouseOASIS | Yes | Declared | Mira (GPT) |
| CloudflareD1OASIS | Yes | Declared | Mira (GPT) |
| CloudflareOASIS | Yes | Declared | Mira (GPT) |
| CloudinaryOASIS | Open | Open | Mira (GPT) |
| CockroachDBOASIS | Yes | Inherited | Mira (GPT) |
| ConnextOASIS | Open | Open | Mira (GPT) |
| ConvexOASIS | Work branch | Work branch | Mira (GPT) |
| CosmosBlockChainOASIS | Open | Open | Mira (GPT) |
| CouchDBOASIS | Yes | Declared | Mira (GPT) |
| CouchbaseOASIS | Yes | Declared | Mira (GPT) |
| CovalentOASIS | Open | Open | Mira (GPT) |
| DaprOASIS | Yes | Declared | Mira (GPT) |
| DatabricksOASIS | Open | Open | Mira (GPT) |
| DecentralandOASIS | Open | Open | Mira (GPT) |
| DenoDeployOASIS | Yes | Declared | Mira (GPT) |
| DiscordOASIS | Open | Open | Mira (GPT) |
| DragonflyOASIS | Yes | Inherited | Mira (GPT) |
| DruidOASIS | Work branch | Work branch | Mira (GPT) |
| DuckDBOASIS | Yes | Declared | Mira (GPT) |
| DuneAnalyticsOASIS | Open | Open | Mira (GPT) |
| DynamoDBOASIS | Yes | Declared | Mira (GPT) |
| EASOASIS | Open | Open | Mira (GPT) |
| ENSOASIS | Open | Open | Mira (GPT) |
| ENSOffchainOASIS | Open | Open | Mira (GPT) |
| EOSIOOASIS | Open | Open | Mira (GPT) |
| EclipseOASIS | Open | Open | Mira (GPT) |
| EdgeSQLiteOASIS | Excluded: internal Edge sync journal | Excluded: internal Edge sync journal | Mira (GPT) |
| EigenLayerOASIS | Open | Open | Mira (GPT) |
| ElasticsearchOASIS | Yes | Declared | Mira (GPT) |
| ElrondOASIS | Open | Open | Mira (GPT) |
| EspressoSystemsOASIS | Open | Open | Mira (GPT) |
| EthereumOASIS | Yes | Declared | Mira (GPT) |
| FantomOASIS | Open | Open | Mira (GPT) |
| FarcasterOASIS | Open | Open | Mira (GPT) |
| FastlyOASIS | Open | Open | Mira (GPT) |
| FaunaOASIS | Work branch | Work branch | Mira (GPT) |
| FhenixOASIS | Open | Open | Mira (GPT) |
| FilecoinOASIS | Open | Open | Mira (GPT) |
| FirebaseOASIS | Yes | Declared | Mira (GPT) |
| FlowOASIS | Open | Open | Mira (GPT) |
| FlyIOOASIS | Yes | Inherited | Mira (GPT) |
| GOMapOASIS | Excluded: map rendering and public routing/search | Excluded: map rendering and public routing/search | Mira (GPT) |
| GUNOASIS | Open | Open | Mira (GPT) |
| GaladrielOASIS | Open | Open | Mira (GPT) |
| GarnetOASIS | Yes | Inherited | Mira (GPT) |
| GelatoNetworkOASIS | Open | Open | Mira (GPT) |
| GitcoinPassportOASIS | Open | Open | Mira (GPT) |
| GoldskyOASIS | Open | Open | Mira (GPT) |
| GoogleCloudOASIS | Yes | Declared | Mira (GPT) |
| GoogleMapsOASIS | Open | Open | Mira (GPT) |
| HEREMapsOASIS | Open | Open | Mira (GPT) |
| HashgraphOASIS | Work branch | Work branch | Mira (GPT) |
| HoloOASIS | Open | Open | Mira (GPT) |
| HoloOASIS.Desktop | Open | Open | Mira (GPT) |
| HoloOASIS.Edge | Excluded: Edge domain replication target | Excluded: Edge domain replication target | Mira (GPT) |
| HoloOASIS.Unity | Open | Open | Mira (GPT) |
| HolonymOASIS | Open | Open | Mira (GPT) |
| HyperlaneOASIS | Open | Open | Mira (GPT) |
| IPFSOASIS | Yes | Declared | Mira (GPT) |
| ImmutableZkEVMOASIS | Open | Open | Mira (GPT) |
| InfluxDBOASIS | Yes | Declared | Mira (GPT) |
| InfuraOASIS | Open | Open | Mira (GPT) |
| IntelOpenVINOOASIS | Excluded: inference runtime | Excluded: runtime version metadata only | Mira (GPT) |
| KeyDBOASIS | Yes | Inherited | Mira (GPT) |
| LanceDBOASIS | Open | Declared, embedded configuration only | Mira (GPT) |
| LayerZeroOASIS | Open | Open | Mira (GPT) |
| LayerZeroV2OASIS | Open | Open | Mira (GPT) |
| LensOASIS | Open | Open | Mira (GPT) |
| LensV2OASIS | Open | Open | Mira (GPT) |
| LineaOASIS | Work branch | Work branch | Mira (GPT) |
| LitProtocolOASIS | Open | Open | Mira (GPT) |
| LitestreamOASIS | Yes | Declared | Mira (GPT) |
| LivepeerOASIS | Open | Open | Mira (GPT) |
| LocalFileOASIS | Yes | Declared | Mira (GPT) |
| LoomOASIS | Open | Open | Mira (GPT) |
| MapLibreOASIS | Excluded: map rendering, routing and place search | Excluded: map rendering, routing and place search | Mira (GPT) |
| MapboxOASIS | Open | Open | Mira (GPT) |
| MarqoOASIS | Work branch | Work branch | Mira (GPT) |
| MatrixOASIS | Yes | Declared | Mira (GPT) |
| MeilisearchOASIS | Yes | Declared | Mira (GPT) |
| MemcachedOASIS | Yes | Declared | Mira (GPT) |
| MidenOASIS | Open | Open | Mira (GPT) |
| MilvusOASIS | Yes | Declared | Mira (GPT) |
| MinIOOASIS | Yes | Inherited | Mira (GPT) |
| MonadOASIS | Open | Open | Mira (GPT) |
| MongoDBOASIS | Yes | Declared | Mira (GPT) |
| MoralisOASIS | Open | Open | Mira (GPT) |
| MoralisStreamsOASIS | Open | Open | Mira (GPT) |
| MotherDuckOASIS | Open | Open | Mira (GPT) |
| NATSJetStreamOASIS | Yes | Declared | Mira (GPT) |
| NEAROASIS | Work branch | Work branch | Mira (GPT) |
| NansenOASIS | Open | Open | Mira (GPT) |
| Neo4jOASIS | Yes | Declared | Mira (GPT) |
| Neo4jOASIS.Aura | Open | Inherited | Mira (GPT) |
| Neo4jOASIS2 | Canonical Neo4j registration | Inherited | Mira (GPT) |
| NeonOASIS | Yes | Inherited | Mira (GPT) |
| NetlifyBlobsOASIS | Yes | Declared | Mira (GPT) |
| NianticLightshipOASIS | Open | Open | Mira (GPT) |
| NileOASIS | Yes | Inherited | Mira (GPT) |
| NostrOASIS | Yes | Declared | Mira (GPT) |
| ONION-Protocol | Open | Open | Mira (GPT) |
| OpenSearchOASIS | Yes | Declared | Mira (GPT) |
| OpenZeppelinDefenderOASIS | Excluded: retired hosted operations API | Excluded: retired hosted operations API | Mira (GPT) |
| OptimismOASIS | Work branch | Work branch | Mira (GPT) |
| OracleDBOASIS | Yes | Declared | Mira (GPT) |
| OracleObjectStorageOASIS | Open | Open | Mira (GPT) |
| OrbitDBOASIS | Open | Open | Mira (GPT) |
| OrionProtocolOASIS | Open | Open | Mira (GPT) |
| PLANOASIS | Open | Open | Mira (GPT) |
| PgVectorOASIS | Yes | Declared | Mira (GPT) |
| PimlicoOASIS | Open | Open | Mira (GPT) |
| PinataOASIS | Open | Open | Mira (GPT) |
| PineconeOASIS | Yes | Declared | Mira (GPT) |
| PinotOASIS | Work branch | Work branch | Mira (GPT) |
| PlanetScaleOASIS | Yes | Declared | Mira (GPT) |
| PocketBaseOASIS | Yes | Declared | Mira (GPT) |
| PolkadotOASIS | Open | Open | Mira (GPT) |
| PolybaseOASIS | Open | Open | Mira (GPT) |
| PolygonIDOASIS | Open | Open | Mira (GPT) |
| PolygonOASIS | Work branch | Work branch | Mira (GPT) |
| PostgreSQLOASIS | Yes | Declared | Mira (GPT) |
| PouchDBOASIS | Yes | Declared | Mira (GPT) |
| PrivyOASIS | Open | Open | Mira (GPT) |
| PrivyServerWalletsOASIS | Open | Open | Mira (GPT) |
| ProofOfHumanityOASIS | Open | Open | Mira (GPT) |
| ProviderNameOASIS | Excluded: provider template | Excluded: provider template | Mira (GPT) |
| PushProtocolOASIS | Open | Open | Mira (GPT) |
| QdrantOASIS | Yes | Declared | Mira (GPT) |
| QuestDBOASIS | Yes | Declared | Mira (GPT) |
| QuickNodeOASIS | Open | Open | Mira (GPT) |
| RadixOASIS | Open | Open | Mira (GPT) |
| RavenDBOASIS | Yes | Declared | Mira (GPT) |
| ReadyPlayerMeOASIS | Excluded: retired hosted API | Excluded | Mira (GPT) |
| ReclaimProtocolOASIS | Open | Open | Mira (GPT) |
| RedisOASIS | Yes | Declared | Mira (GPT) |
| RedshiftOASIS | Open | Open | Mira (GPT) |
| ReservoirOASIS | Open | Open | Mira (GPT) |
| RitualOASIS | Open | Open | Mira (GPT) |
| RoninOASIS | Open | Open | Mira (GPT) |
| RootstockOASIS | Open | Open | Mira (GPT) |
| SEEDSOASIS | Open | Open | Mira (GPT) |
| SOLANAOASIS | Yes | Declared | Mira (GPT) |
| SOLIDOASIS | Yes | Declared | Mira (GPT) |
| SQLLiteDBOASIS | Yes | Declared | Mira (GPT) |
| SQLServerDBOASIS | Yes | Declared | Mira (GPT) |
| SafeOASIS | Open | Open | Mira (GPT) |
| ScrollOASIS | Work branch | Work branch | Mira (GPT) |
| ScuttlebuttOASIS | Open | Open | Mira (GPT) |
| ScyllaDBOASIS | Yes | Declared | Mira (GPT) |
| SeiOASIS | Open | Open | Mira (GPT) |
| SelfProtocolOASIS | Open | Open | Mira (GPT) |
| SignProtocolOASIS | Open | Open | Mira (GPT) |
| SnowflakeOASIS | Open | Open | Mira (GPT) |
| SolrOASIS | Yes | Declared | Mira (GPT) |
| StargateOASIS | Open | Open | Mira (GPT) |
| StarknetOASIS | Open | Open | Mira (GPT) |
| StellarOASIS | Work branch | Work branch | Mira (GPT) |
| StoryProtocolOASIS | Open | Open | Mira (GPT) |
| SubqueryOASIS | Open | Open | Mira (GPT) |
| SuiOASIS | Work branch | Work branch | Mira (GPT) |
| SuiZkLoginOASIS | Open | Open | Mira (GPT) |
| SupabaseOASIS | Yes | Declared | Mira (GPT) |
| SurrealDBOASIS | Yes | Declared | Mira (GPT) |
| SynapseOASIS | Open | Open | Mira (GPT) |
| TONOASIS | Open | Open | Mira (GPT) |
| TRONOASIS | Work branch | Work branch | Mira (GPT) |
| TablelandOASIS | Work branch | Work branch | Mira (GPT) |
| TelegramOASIS | Open | Open | Mira (GPT) |
| TelosOASIS | Open | Open | Mira (GPT) |
| TemporalOASIS | Work branch | Work branch | Mira (GPT) |
| TenderlyOASIS | Open | Open | Mira (GPT) |
| TheGraphOASIS | Open | Open | Mira (GPT) |
| TheSandboxOASIS | Open | Open | Mira (GPT) |
| ThreeFoldOASIS | Open | Open | Mira (GPT) |
| TigrisOASIS | Yes | Declared | Mira (GPT) |
| TimescaleDBOASIS | Yes | Inherited | Mira (GPT) |
| TursoOASIS | Yes | Declared | Mira (GPT) |
| TypesenseOASIS | Yes | Declared | Mira (GPT) |
| UpstashOASIS | Yes | Declared | Mira (GPT) |
| UrbitOASIS | Work branch | Work branch | Mira (GPT) |
| ValKeyOASIS | Yes | Inherited | Mira (GPT) |
| VercelKVOASIS | Yes | Declared | Mira (GPT) |
| WRLD3DOASIS | Open | Open | Mira (GPT) |
| WakuOASIS | Work branch | Work branch | Mira (GPT) |
| WeaviateOASIS | Yes | Declared | Mira (GPT) |
| Web3CoreOASIS | Open | Open | Mira (GPT) |
| WorldIDOASIS | Open | Open | Mira (GPT) |
| WormholeOASIS | Open | Open | Mira (GPT) |
| XMTPOASIS | Open | Open | Mira (GPT) |
| XRPLOASIS | Work branch | Work branch | Mira (GPT) |
| XataOASIS | Open | Open | Mira (GPT) |
| ZapperOASIS | Open | Open | Mira (GPT) |
| ZcashOASIS | Open | Open | Mira (GPT) |
| ZeroDevOASIS | Open | Open | Mira (GPT) |
| ZillizOASIS | Yes | Declared | Mira (GPT) |
| ZkSyncOASIS | Open | Open | Mira (GPT) |
| ZkSyncSSOOASIS | Open | Open | Mira (GPT) |
| deBridgeOASIS | Open | Open | Mira (GPT) |
| zkPassOASIS | Open | Open | Mira (GPT) |
