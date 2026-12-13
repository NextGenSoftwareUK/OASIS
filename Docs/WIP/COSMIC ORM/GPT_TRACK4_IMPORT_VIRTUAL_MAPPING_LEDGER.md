# Track 4 native import and virtual mapping — Mira (GPT)

- 2026-12-13 — Mira (GPT) verified the BootLoader caller-supplied registry at `49994596f9`. All 4 registry tests passed for 197 registered provider identities with zero skips. The real-engine workflows remain separate evidence for newly registered scopes.

- 2026-12-13 — Mira (GPT) recorded the runner capacity and new provider checks under the existing [CI runner capacity owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#ci-runner-capacity-2026-12-05-more-ci-runner-capacity-decision-paid). The owner action carries the current run status.

- 2026-12-13 — Mira (GPT) verified all 4 caller-supplied registry tests at `5d8aac283b` for 201 registered provider identities with zero skips. The ZKsync OS test fixture compiled independently. Its real-engine run is queued.

The master roadmap on `origin/master` lists **240/240 provider projects** with an exact name match against the provider project files in Development `d69e473b8f`. No provider is excluded from this inventory. The older Phase 2 matrix uses a broader 248-project scan.

| Measure | Done/total | Evidence |
| --- | --- | --- |
| Master provider inventory | 240/240 | Exact provider project name match |
| Caller-supplied native import registration on audited Development baseline | 63/240 | `NativeImportReaders.SupportedTypes` mapped to project names |
| LocalFile and Litestream provider integration checks | 3/3 | Real JSON and SQLite files, zero skipped |
| Audited virtual query source coverage in the verified batch | 203/240 | Direct or derived query interfaces and audited inherited adapters. |
| Caller-supplied native import registrations | 205/240 | Includes Algolia, QuickNode, ZKsync SSO, Onion, Holochain, Cargo Gems and Ankr Celo with live acceptance open. |
| Cited exclusions | 15/240 | Two Holochain platform wrappers, two Edge runtime components, a provider template, an inference runtime, two map renderers and the retired Defender, Ready Player Me and Niantic Unity Maps APIs, plus the retired Galadriel L1 and Zapper REST providers and the shared Web3Core EVM client and the Neo4j Aura compatibility constructor. |
| Earlier paired engine receipts reconciled | 34/240 | Named engine fixture coverage linked below. |
| Providers with scoped engine evidence recorded | 183/240 | 149 current-batch receipts and 34 earlier paired receipts. |
| Caller-supplied native import registration verified for the audited source scope | 198/240 | Adds LocalFile, JetStream, Cloudflare D1, Nostr, Matrix, Deno KV, Ethereum, Memcached, Workers KV, Dapr, Appwrite, Netlify Blobs, Bluesky, Base, Druid, Waku, Tableland, Optimism, Bitcoin Core, Stellar, NEAR, Aptos, Urbit, Pinot, XRP Ledger, Temporal, TRON, Fauna, Scroll, Linea, Polygon, Sui, Hedera, Monad, Ronin, Arbitrum, Avalanche, BNB Smart Chain, Basechain, Fantom Opera, Marqo, Convex, Xata Core, Cosmos Hub, Celestia, Abstract, Berachain, Sei, ZKsync Era, Immutable zkEVM, TON, Radix, Algorand, Starknet, Polkadot, Bittensor, Cardano, Story, Rootstock, MultiversX, Zcash, Flow, Decentraland, Eclipse, Akash, Polybase, Ethereum Attestation Service, Blockscout, Wormhole, GUN, Farcaster and LayerZero V2, Filecoin, Sign Protocol, Stacks, Chainflip, Chainlink, ENS, Vaulta, Telos, Axelar, Lens V3, Lens V2 EigenLayer and Goldsky to the audited baseline. |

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
- 2026-12-12 — Mira (GPT) confirmed LayerZeroOASIS native import and virtual mapping after the Development merge. [Provider CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/48945193621)
- 2026-12-12 — Mira (GPT) confirmed HyperlaneOASIS native import and virtual mapping after the Development merge. [Provider CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/48945193778)
- 2026-12-12 — Mira (GPT) confirmed deBridgeOASIS native import and virtual mapping after the Development merge. [Provider CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/48945193662)
- 2026-12-12 — Mira (GPT) confirmed SynapseOASIS native import and virtual mapping after the Development merge. [Provider CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/48945193691) [Web4 connection form](https://github.com/NextGenSoftwareUK/Web4Site/commit/e7d1d18ff9cb5597da0e79d531a85d4037f6d3f6)
- 2026-12-12 — Mira (GPT) verified ChainLinkOASIS native import and typed virtual query projections after merging Development. [Real-provider CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/48945193773) · [Web4 connection form](https://github.com/NextGenSoftwareUK/Web4Site/commit/b06e43a)
- 2026-12-12 — Mira (GPT) verified ENSOASIS native import and typed virtual query projections after merging Development. [Real-provider CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/48963217057) · [Web4 connection form](https://github.com/NextGenSoftwareUK/Web4Site/commit/b06e43a)
- 2026-12-12 — Mira (GPT) verified EOSIOOASIS (Vaulta) native import and typed virtual query projections after merging Development. [Real-provider CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/48963217051) · [Web4 connection form](https://github.com/NextGenSoftwareUK/Web4Site/commit/dc4c78d)
- 2026-12-12 — Mira (GPT) verified TelosOASIS native import and typed virtual query projections after merging Development. [Real-provider CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/48963217051) · [Web4 connection form](https://github.com/NextGenSoftwareUK/Web4Site/commit/dc4c78d)
- 2026-12-12 — Mira (GPT) verified finalized Axelar transactions and typed virtual query projections. [Real-provider CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/48963217281) · [Web4 connection form](https://github.com/NextGenSoftwareUK/Web4Site/commit/ea327ee)
- 2026-12-12 — Mira (GPT) verified finalized EigenLayer and Lens V3 mainnet logs and historical Lens V2 Polygon logs with virtual projections. [Real-provider CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/48963217078) · [Lens Web4 forms](https://github.com/NextGenSoftwareUK/Web4Site/commit/47c6e8e1b868d6b658aa7b6cb76ea9f9f7a93698) · [EigenLayer Web4 form](https://github.com/NextGenSoftwareUK/Web4Site/commit/49abd54)
- 2026-12-12 — Mira (GPT) verified exact public Goldsky GraphQL entities, cursor scoping and virtual field projection. [Live Goldsky CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/48965050509) · [Web4 connection form](https://github.com/NextGenSoftwareUK/Web4Site/commit/d1fdae023ad59b946a3be5da43e638d90a8914d2)
- 2026-12-12 — Mira (GPT) revalidated already published Stacks, Sign Protocol, Chainflip, Polkadot, Bittensor, Story, Rootstock, Cosmos Hub, Celestia and Akash after merging Development. [Stacks CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/48964202879) · [SignScan CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/48964202844) · [Substrate CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/48964202818) · [EVM CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/48963217078) · [CometBFT CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/48963217281)
- 2026-12-12 — Mira (GPT) revalidated Filecoin on canonical finalized Lotus messages and receipts after the public node pruned the old fixed fixture. Matrix and Nostr passed on the Synapse server and a real relay. Managed Deno KV and LanceDB access remain in ACTIONS-FOR-DAVID.md after isolated denokv and embedded LanceDB SDK passes. [Filecoin CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/48965754803) · [Matrix CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/48965578624) · [Nostr CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/48965578650) · [Deno KV CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/48965578610) · [LanceDB CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/48965578637)
- 2026-12-12 — Mira (GPT) revalidated the Eclipse native reader against canonical recent finalized blocks after the older fixed signatures stopped resolving. The registry checks and thirteen Web4 form claims passed CI. [Eclipse CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/48966448757) · [Registry CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/48965050290) · [Web4 forms CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/48966821856)
- 2026-12-12 — Mira (GPT) revalidated EAS, Decentraland, Cardano, Wormhole, Farcaster and GUN on the merged work branch. [EAS CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/48965348157) · [Decentraland CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/48965348071) · [Cardano CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/48965348118) · [Wormhole CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/48965208210) · [Farcaster CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/48965208178) · [GUN CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/48965208235)
- 2026-12-05 — Mira (GPT) reviewed the NianticLightshipOASIS map adapter. Niantic Spatial shut down the Unity Maps SDK endpoints in October 2025, and this OASIS project reports every map operation unavailable. The project remains in the provider inventory. [Niantic Spatial sunset notice](https://www.nianticspatial.com/products/maps-sdk-notice) · [OASIS map adapter](https://github.com/NextGenSoftwareUK/OASIS/blob/b9d52cbcee302f8a79e3698fb2f1a94ef594b19f/Providers/Maps/NextGenSoftware.OASIS.API.Providers.NianticLightshipOASIS/NianticLightshipOASIS.cs)
- 2026-12-05 — Mira (GPT) verified native finalized Chainflip Berghain SCALE extrinsics, with Polkadot and Bittensor regressions passing. [Real-engine CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47509841806) · [Web4 form](https://github.com/NextGenSoftwareUK/Web4Site/commit/50085ee402d5771a5a3077c817a28e08b2c1979a)
- 2026-12-05 — Mira (GPT) verified exact Stacks mainnet transactions anchored below the stable Bitcoin burn height. [Real-engine CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47509660009) · [Web4 form](https://github.com/NextGenSoftwareUK/Web4Site/commit/50085ee402d5771a5a3077c817a28e08b2c1979a)
- 2026-12-05 — Mira (GPT) verified official SignScan mainnet EVM attestation identities and typed timestamp fields. [Real-engine CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47508714500) · [Web4 form](https://github.com/NextGenSoftwareUK/Web4Site/commit/9441e52ec3d2cc46f978054b2b20c1a969e3bd72)
- 2026-12-05 — Mira (GPT) verified exact Filecoin Lotus mainnet message CIDs with finalized-anchor, unreplaced execution receipts. [Real-engine CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47509241884) · [Web4 form](https://github.com/NextGenSoftwareUK/Web4Site/commit/dc4c78dbb38ac9020576b0459bba8e6c4ba7d26e)
- 2026-12-05 — Mira (GPT) verified exact mainnet LayerZero V2 messages from Ethereum to BNB Chain and TRON including typed pathway and delivery fields. [Real-engine CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47508987024) · [Web4 form](https://github.com/NextGenSoftwareUK/Web4Site/commit/9441e52ec3d2cc46f978054b2b20c1a969e3bd72)
- 2026-12-05 — Mira (GPT) verified exact mainnet Farcaster casts and typed metadata against a public Snapchain-compatible node. [Real-engine CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47508153358) · [Web4 form](https://github.com/NextGenSoftwareUK/Web4Site/commit/218db4aa7b5bf6582ad7bec6cf5a6286fd5d68e9)
- 2026-12-05 — Mira (GPT) verified native GUN graph nodes with link and scalar projections on the pinned disposable relay. [Real-engine CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47508153264) · [Web4 form](https://github.com/NextGenSoftwareUK/Web4Site/commit/31a8470583f10fc89cf2e06583535c18c0032aa4)
- 2026-12-05 — Mira (GPT) verified original Wormhole mainnet signed VAA bytes and binary envelope fields from the official archive. [Real-engine CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47508555665) · [Web4 form](https://github.com/NextGenSoftwareUK/Web4Site/commit/6bf1bcdcc7b05c7ceb2e6ce2b76ed0949c6f43b5)
- 2026-12-05 — Mira (GPT) verified exact indexed Ethereum transactions with typed gas and lossless wei amounts on Blockscout. [Real-engine CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47508386476) · [Web4 form](https://github.com/NextGenSoftwareUK/Web4Site/commit/6bf1bcdcc7b05c7ceb2e6ce2b76ed0949c6f43b5)
- 2026-12-05 — Mira (GPT) verified caller-selected Ethereum attestations from the official EASScan index with typed metadata. [Real-engine CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47507869394) · [Web4 form](https://github.com/NextGenSoftwareUK/Web4Site/commit/31a8470583f10fc89cf2e06583535c18c0032aa4)
- 2026-12-05 — Mira (GPT) verified native collection reads on the pinned official self-hosted Polybase node. [Real-engine CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47506419115) · [Web4 form](https://github.com/NextGenSoftwareUK/Web4Site/commit/4af261e4b4)
- 2026-12-05 — Mira (GPT) verified exact committed Akash mainnet transactions on the official CometBFT API. Three tests passed including Cosmos Hub and Celestia regressions. [CometBFT CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47507120489) · [Web4 form](https://github.com/NextGenSoftwareUK/Web4Site/commit/45dcd0dc28832cbfd046984b93df01d8ec8b70db)
- 2026-12-05 — Mira (GPT) verified finalized Eclipse SVM transactions verified by signature and network genesis. [Real engine CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47506858659) · [Web4 form](https://github.com/NextGenSoftwareUK/Web4Site/commit/e49ce74ad98a4ec869d8064597a0149cd6213e00)
- 2026-12-05 — Mira (GPT) verified Catalyst manifests verified against immutable scene CIDs. [Real engine CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47506585135) · [Web4 form](https://github.com/NextGenSoftwareUK/Web4Site/commit/e49ce74ad98a4ec869d8064597a0149cd6213e00)
- 2026-12-05 — Mira (GPT) verified sealed Flow Access API events and typed Cadence fields. [Real engine CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47506419141) · [Web4 form](https://github.com/NextGenSoftwareUK/Web4Site/commit/503e7924b4)
- 2026-12-05 — Mira (GPT) verified Neo4j V2, Memcached, Cloudflare Workers KV and Dapr in CI. The Neo4j V2 compatibility package uses the canonical Neo4j registry identity. [Neo4j](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47478155800) · [Memcached](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47478661745) · [Cloudflare workerd](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47479160574) · [daprd and Redis](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47479450103)

- 2026-12-05 — Mira (GPT) verified application data reads and virtual projection for Appwrite on self-hosted Appwrite, Netlify Blobs on the official filesystem runtime, Bluesky on the official PDS, and Base on the scoped Anvil chain fixture. [Appwrite](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47480087090) · [Netlify](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47480615929) · [Bluesky](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47481614766) · [Base Anvil job](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47481260695/job/145552512503)

- 2026-12-05 — Mira (GPT) verified Druid, Waku, Tableland and Optimism with scoped fixture engines. [Druid](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47482925280) · [Waku](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47482925366) · [Tableland](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47482597509) · [Optimism Anvil](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47481260695/job/145552512533)

- 2026-12-05 — Mira (GPT) reconciled six earlier scoped native-and-virtual engine results under claim `f790bcf348`. The successful test classes explicitly page native application rows and run filtered virtual queries. Zilliz uses its provider identity against the real Milvus engine, with managed-service acceptance separate. The BigQuery emulator run is recorded as protocol evidence and receives no real-engine credit. [Pinecone Local](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46848299862) · [Milvus and Zilliz](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46848299831) · [Weaviate](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46848299767) · [Meilisearch](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46848300390) · [Typesense](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46848299941) · [BigQuery protocol](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46848299955)

- 2026-12-05 — Mira (GPT) reconciled three earlier scoped results under claim `71a426da52`. Each passing integration test reads owned native records and verifies filtered virtual projection. Azure Blob and Firebase use the vendors’ local emulators, with hosted acceptance separate. [RavenDB](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46851135386) · [Azurite](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46851135449) · [Firebase Realtime Database emulator](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46851135380)

- 2026-12-05 — Mira (GPT) verified the earlier ArangoDB and Turso import and virtual mapping checks. Each engine suite passed both tests with zero skips. Turso evidence covers the pinned local libSQL engine. [ArangoDB CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46583292526) · [Turso/libSQL CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46583840591)

- 2026-12-05 — Mira (GPT) verified confirmed Bitcoin Core transactions on disposable regtest. The CI test checked exact transaction identities, paged reads, and virtual projection after mining fixture payments. One test passed with zero skips. [Bitcoin Core CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47483538027)

- 2026-12-05 — Mira (GPT) verified paired import and virtual mapping tests for SurrealDB 2 and 3, Couchbase, DynamoDB Local, Oracle Free, and the PlanetScale reader against MySQL and MariaDB. Each engine execution passed both integration tests with zero skips. Managed AWS and PlanetScale verification remains open. [SurrealDB](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46651839163) · [Couchbase](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46581828758) · [DynamoDB Local](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46559968922) · [Oracle Free](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46575632556) · [MySQL and MariaDB](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46555391331)

- 2026-12-05 — Mira (GPT) verified paired import and virtual mapping coverage on CouchDB 3.5.1, SQL Server and ClickHouse. All three focused tests passed with zero skips and call both native record reads and virtual predicates. [CouchDB](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46555641020) · [SQL Server](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46481081291) · [ClickHouse](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46496361732)

- 2026-12-05 — Mira (GPT) ran the staged Bitcoin registry and virtual contract tests against the 82-provider snapshot. Four tests passed with zero skips. The Railway dependency manifest passed and all 240 master-list project rows were present and unique.

- 2026-12-05 — Mira (GPT) verified exact finalized NEAR writes on the local sandbox and Stellar Horizon transactions on the standalone quickstart network. Both provider integration tests passed with zero skips. Web4 provider forms were tested separately. [NEAR CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47484333762) · [Stellar CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47485603451)

- 2026-12-05 — Mira (GPT) verified exact committed Aptos transactions on the official CLI local testnet. The test published and initialized a Move package and exercised native paging, virtual projection and wrong-chain refusal with zero skips. [Aptos CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47485726490)

- 2026-12-05 — Mira (GPT) verified PostgreSQL and TimescaleDB import and virtual mapping through their actual engines. Both jobs passed the paired integration test with zero skips, including TimescaleDB hypertable reads. [PostgreSQL and TimescaleDB CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46410216371)

- 2026-12-05 — Mira (GPT) verified owned Urbit Eyre scry import and virtual mapping on a disposable fake ship with two application records. One real integration test passed with zero skips. The Web4 form tests passed separately. [Urbit CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47485061541) · [Web4 form](https://github.com/NextGenSoftwareUK/Web4Site/commit/afe1ebc94e8fb1862183b6f4b494f2e375f1146f)

- 2026-12-05 — Mira (GPT) verified Apache Pinot application-row import and virtual mapping. The CI fixture ingested two JSON segments into a native Pinot table, then checked their typed projection and stable keys with zero test skips. [Apache Pinot CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47487060577) · [Web4 form](https://github.com/NextGenSoftwareUK/Web4Site/commit/84cf6e2c9bbd66ed05bea67f1bbdd5509670b244)

- 2026-12-05 — Mira (GPT) published the verified 87-provider registry and 72 scoped engine receipts to [Development](https://github.com/NextGenSoftwareUK/OASIS/commit/b0eebaba20183459abc4ef50d16826bb9e48f127) and mirrored six documentation files to [master](https://github.com/NextGenSoftwareUK/OASIS/commit/fd56a4c0b14deaa6581fca2fdb9bdabfb5628e4c). All four focused registry and virtual contract tests passed with zero skips. The ledger matched the 240 master provider names exactly, and Railway manifest validation passed.

- 2026-12-05 — Mira (GPT) verified XRP Ledger exact transaction import and typed virtual projection on standalone rippled. The fixture now preserves canonical transaction field casing and reads the validated recipient history. [XRP Ledger CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47487438720)

- 2026-12-05 — Mira (GPT) verified exact Temporal workflow history import and virtual projection on a disposable real server with a registered workflow worker and two application signals. [Temporal CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47487451644)

- 2026-12-05 — Mira (GPT) verified that the hosted Fauna service ended on May 30, 2025. The original server is available as open source, and the repository already has a passing local Fauna 6.6.0 storage fixture. Track 4 remains open for self-hosted collection reads and virtual mapping. [Fauna announcement](https://fauna-livid.vercel.app/blog/the-future-of-fauna) · [Official self-hosted source](https://github.com/fauna/faunadb) · [Existing local engine CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46195023225)

- 2026-12-05 — Mira (GPT) verified exact solidified TRON transfers on private Java-Tron and Fauna snapshot paging, typed virtual projection and cross-collection cursor rejection on the official self-hosted engine. Both paired tests passed with zero skips. [TRON CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47488933640) · [Fauna CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47489631879)

- 2026-12-05 — Mira (GPT) reviewed ReadyPlayerMeOASIS under claim `28bd7535c6`. Its shipping adapter calls Ready Player Me’s hosted v2 avatar API. Netflix’s counsel records the closure of Ready Player Me services on January 31, 2026. The provider project remains in the inventory with a cited exclusion because the native API it targets has retired. [Official closure statement](https://www.cobalt.legal/news-cases/netflix-acquired-gaming-avatar-maker-ready-player-me/) · [OASIS provider source](https://github.com/NextGenSoftwareUK/OASIS/blob/b0eebaba20183459abc4ef50d16826bb9e48f127/Providers/Maps/NextGenSoftware.OASIS.API.Providers.ReadyPlayerMeOASIS/ReadyPlayerMeOASIS.cs)

- 2026-12-05 — Mira (GPT) reviewed XataOASIS under claim `cde1f8ee96`. The shipping adapter uses the hosted Xata Lite REST API. Xata still documents the classic service as Xata Lite. Xata Core runs unmodified PostgreSQL and supports self-hosting. The master inventory retains the provider, with Core SQL import and virtual mapping under a separate claim. [Xata Lite announcement](https://xata.io/blog/xata-postgres-with-data-branching-and-pii-anonymization) · [Xata Core](https://xata.io/open-source/xata-core)
- 2026-12-05 — Mira (GPT) verified three historical Scroll WETH events and two finalized-contract fixture tests covering Linea and Polygon PoS. The tests verified native event identity and typed virtual projections. [Scroll CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47490925679) · [Linea and Polygon CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47490925732)

- 2026-12-05 — Mira (GPT) verified Sui checkpointed transactions on the pinned official local network with GraphQL and Hedera native transaction windows on the official mainnet mirror. Both paired suites passed, covering forward paging and typed virtual projections. [Sui CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47490288619) · [Hedera CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47490659061)

- 2026-12-05 — Mira (GPT) verified exact finalized Monad and Ronin wrapped-token logs, pagination and typed virtual projections in two real mainnet fixtures. [Monad and Ronin CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47492600530) · [Web4 contract](https://github.com/NextGenSoftwareUK/Web4Site/commit/087e9678cca712dc635446abef8f0d95019ae6e5)

- 2026-12-05 — Mira (GPT) verified exact finalized Arbitrum One and Avalanche C-Chain logs. Two real-mainnet tests passed, covering pagination, contract identity and typed virtual projections. [Arbitrum and Avalanche CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47492100944) · [Web4 forms](https://github.com/NextGenSoftwareUK/Web4Site/commit/f762bd91c20e14a458d3486cacdb515ac6dcdf41)

- 2026-12-05 — Mira (GPT) verified the merged 100-registration batch with four BootLoader contract tests and zero skips. The first merged pass identified the missing XRP Ledger project reference. After restoring it, both subsequent exact snapshots passed. Removed 266 private build directories after the final check and retained the one attached worktree for ongoing coverage.
- 2026-12-05 — Mira (GPT) confirmed that Polybase publishes a runnable node with the existing v0 collection API, and Reservoir’s hosted NFT API sunset announcement points to a self-hosted indexer. Both rows remain open for real-engine coverage. [Polybase node API](https://github.com/polybase/polybase-db#api) · [Reservoir announcement](https://x.com/reservoir0x/status/1912207186941313091)

- 2026-12-05 — Mira (GPT) verified finalized mainnet BNB Smart Chain, Basechain and Fantom Opera logs, including native identities and typed virtual projections. [BNB and Base CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47492565131) · [Fantom Opera CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47493159718)
- 2026-12-05 — Mira (GPT) verified exact native Marqo documents with the official engine and typed Convex documents with stable snapshot paging on its self-hosted backend. [Marqo CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47491747808) · [Convex CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47491747725)

- 2026-12-05 — Mira (GPT) verified Xata Core branch SQL table discovery, PostgreSQL tuple identity, import paging and typed virtual projection against the official Xata PostgreSQL engine image. Hosted control-plane routing has its own qualification scope. [Xata engine CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47493233864) · [Web4 forms](https://github.com/NextGenSoftwareUK/Web4Site/commit/fa66f94e07ed768717d18688e954fd74d5679b0d)

- 2026-12-05 — Mira (GPT) verified exact committed Cosmos Hub and Celestia transactions against public mainnet CometBFT nodes. Two tests passed for raw-byte SHA-256 identity, chain and cursor scope, and typed execution and gas fields. [CometBFT CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47493853945) · [Web4 forms](https://github.com/NextGenSoftwareUK/Web4Site/commit/351a88f5f8dcd8b374de317f7a1a4625f7cd7da6)

- 2026-12-05 — Mira (GPT) reconciled 100 verified reader factories with 100 public registry entries. The initial publication exposed 91 entries because nine verified factories were absent from the supported-provider list. The BootLoader contract now checks both directions for every provider enum. The four registry tests passed. Removed 266 private build directories.

- 2026-12-05 — Mira (GPT) verified Abstract, Berachain, Sei and ZKsync finalized event paging, Immutable zkEVM block-hash-pinned events, and TON, Radix and Algorand native transaction pagination and typed projection. [Four EVM networks](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47494235051) · [Immutable](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47494324805) · [TON](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47495232923) · [Radix](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47495484620) · [Algorand](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47496345717)

- 2026-12-05 — Mira (GPT) ran the four BootLoader registry tests against the 116-reader batch. All passed with zero skips. Removed 278 private build directories.

- 2026-12-05 — Mira (GPT) audited HoloOASIS.Desktop and HoloOASIS.Unity. Both constructors delegate storage to canonical HoloOASIS. Desktop is an obsolete compatibility wrapper, and Unity supplies platform hosting and conductor bindings. The runtime’s app cells own the data, so the two wrapper projects remain in the inventory as cited exclusions from independent native readers. The canonical HoloOASIS row stays open. [Holochain application architecture](https://developer.holochain.org/concepts/2_application_architecture/) · [Desktop wrapper](https://github.com/NextGenSoftwareUK/OASIS/blob/4b1a1b561b7259209a957c7b21234403a1c23fa3/Providers/Network/NextGenSoftware.OASIS.API.Providers.HoloOASIS.Desktop/HoloOASIS.cs) · [Unity wrapper](https://github.com/NextGenSoftwareUK/OASIS/blob/4b1a1b561b7259209a957c7b21234403a1c23fa3/Providers/Network/NextGenSoftware.OASIS.API.Providers.HoloOASIS.Unity/HoloOASIS.cs)

- 2026-12-05 — Mira (GPT) verified L1-settled Starknet receipts, finalized Polkadot and Bittensor SCALE extrinsics, confirmed Cardano Koios transactions, finalized Story and checkpointed Rootstock logs, notarized MultiversX transactions, and mined Zcash confirmations. [Starknet](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47505343774) · [Polkadot and Bittensor](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47505664740) · [Cardano](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47505829559) · [Story and Rootstock](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47506059481) · [MultiversX](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47506099267) · [Zcash](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47506419134)

| Provider project | Import registered on Development | Virtual query source | Track 4 audit owner |
| --- | --- | --- | --- |
| AWSOASIS | Yes | Inherited | Mira (GPT) |
| AWSS3OASIS | Yes | Inherited | Mira (GPT) |
| AbstractOASIS | Verified batch | Verified batch | Mira (GPT) |
| ActivityPubOASIS | Yes | Declared | Mira (GPT) |
| AkashOASIS | Verified batch | Verified batch | Mira (GPT) |
| AlchemyOASIS | Two Ethereum ERC-721 contracts, [CI 49079425770](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49079425770) | Exact token IDs, scoped cursors and cached metadata field projection passed | Mira (GPT) |
| AlgoliaOASIS | Registered, live fixture pending | Reader implemented, live fixture pending | Mira (GPT) |
| AlgorandOASIS | Verified batch | Verified batch | Mira (GPT) |
| AnkrOASIS | Public Celo block metadata registered. Live CI pending. The Ethereum RPC requires a dedicated Ankr project key. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#ankr-native-web4-cql-access) | Celo field projection implemented. The hosted teaching fixture remains open. | Mira (GPT) |
| AppwriteOASIS | Yes | Declared | Mira (GPT) |
| AptosOASIS | Verified batch | Verified batch | Mira (GPT) |
| ArangoDBOASIS | ArangoDB, [CI 46583292526](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46583292526) | Scoped virtual projection in the paired fixture. | Mira (GPT) |
| ArbitrumOASIS | Verified batch | Verified batch | Mira (GPT) |
| ArcadeDBOASIS | ArcadeDB, [CI 46664016907](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46664016907) | Scoped virtual projection in the paired fixture. | Mira (GPT) |
| ArweaveOASIS | Yes | arlocal virtual projection, [CI 47475896504](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47475896504) | Mira (GPT) |
| AvalancheOASIS | Verified batch | Verified batch | Mira (GPT) |
| AxelarOASIS | Verified batch | Verified batch | Mira (GPT) |
| AztecOASIS | Finalized testnet block metadata, [CI 49078401393](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49078401393) | Block identity, cursor binding, future height rejection and native field projection passed | Mira (GPT) |
| AzureCosmosDBOASIS | Yes | Declared | Mira (GPT) |
| AzureStorageOASIS | Azurite local Blob service, [CI 46851135449](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46851135449) | Scoped virtual projection in the paired fixture. | Mira (GPT) |
| BNBChainOASIS | Verified batch | Verified batch | Mira (GPT) |
| BaseOASIS | Yes | Declared | Mira (GPT) |
| BasechainOASIS | Verified batch | Verified batch | Mira (GPT) |
| BerachainOASIS | Verified batch | Verified batch | Mira (GPT) |
| BiconomyOASIS | [Live CI 49071696278](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49071696278) | Public MEE chain identity, stable paging and virtual projection | Mira (GPT) |
| BigQueryOASIS | BigQuery protocol emulator, [CI 46848299955](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46848299955) | Protocol projection only. Real engine acceptance remains open. | Mira (GPT) |
| BitcoinOASIS | Verified batch | Verified batch | Mira (GPT) |
| BittensorOASIS | Verified batch | Verified batch | Mira (GPT) |
| BlockStackOASIS | Verified batch | Verified batch | Mira (GPT) |
| BlockscoutOASIS | Verified batch | Verified batch | Mira (GPT) |
| BlueSkyOASIS | Yes | Declared | Mira (GPT) |
| CardanoOASIS | Verified batch | Verified batch | Mira (GPT) |
| CargoOASIS | Original Ethereum Cargo Gems transfers registered. Live CI pending. The historical marketplace API host has no DNS record. A maintained native catalogue or roster decision is pending. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#cargo-native-nft-catalogue-for-web4-cql) | Exact transfer projection implemented. Hosted marketplace projection awaits its own fixture. | Mira (GPT) |
| CassandraOASIS | Apache Cassandra, [CI 46695782887](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46695782887) | Scoped virtual projection in the paired fixture. | Mira (GPT) |
| CelestiaOASIS | Verified batch | Verified batch | Mira (GPT) |
| CeramicOASIS | Owned Ceramic One signed stream, [CI 49083777605](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49083777605) | Bridge restart, exact stream binding, string values and scoped projection passed | Mira (GPT) |
| ChainLinkOASIS | Verified batch | Verified batch | Mira (GPT) |
| ChainflipOASIS | Verified batch | Verified batch | Mira (GPT) |
| ChainlinkFunctionsOASIS | [Live Ethereum CI 49071450041](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49071450041) for surviving public subscriptions. Mainnet Functions service deprecated June 30, 2026. [Chainlink notice](https://docs.chain.link/chainlink-functions) | Finalized subscription metadata and virtual projection | Mira (GPT) |
| ChromaOASIS | Chroma, [CI 46724890450](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46724890450) | Scoped virtual projection in the paired fixture. | Mira (GPT) |
| CivicOASIS | Finalized Polygon gateway networks, [CI 49076769289](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49076769289) | Source discovery, record reads and mapped projection passed | Mira (GPT) |
| ClickHouseOASIS | Yes | Declared | Mira (GPT) |
| CloudflareD1OASIS | Cloudflare D1 local Explorer, [CI 47474774137](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47474774137) | Scoped virtual projection in the paired fixture. | Mira (GPT) |
| CloudflareOASIS | Yes | Declared | Mira (GPT) |
| CloudinaryOASIS | [Live public demo CI 49071941875](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49071941875) | Exact JPEG metadata import, paging and virtual dimensions | Mira (GPT) |
| CockroachDBOASIS | Yes | Inherited | Mira (GPT) |
| ConnextOASIS | Historical Ethereum XCalled events, [CI 49080412531](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49080412531) | Exact origin identity, paging, foreign log rejection and projected fields passed | Mira (GPT) |
| ConvexOASIS | Verified batch | Verified batch | Mira (GPT) |
| CosmosBlockChainOASIS | Verified batch | Verified batch | Mira (GPT) |
| CouchDBOASIS | Yes | Declared | Mira (GPT) |
| CouchbaseOASIS | Couchbase, [CI 46581828758](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46581828758) | Scoped virtual projection in the paired fixture. | Mira (GPT) |
| CovalentOASIS | GoldRush Foundational API access requires a protected key and an approved catalogue. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#authorized-native-analytics-and-privy-teaching-access-for-web4-cql) | Hosted projection awaits the native fixture. | Mira (GPT) |
| DaprOASIS | daprd and Redis, [CI 47479450103](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47479450103) | Scoped virtual projection in the paired fixture. | Mira (GPT) |
| DatabricksOASIS | Blocked on managed acceptance. The Actions repository has no Databricks workspace, token or warehouse secret listed. Existing owner action records the access needed for a read-only Unity Catalog fixture. [Databricks SQL API sample](https://docs.databricks.com/aws/en/dev-tools/sql-execution-tutorial) | Same warehouse fixture blocker | Mira (GPT) |
| DecentralandOASIS | Verified batch | Verified batch | Mira (GPT) |
| DenoDeployOASIS | standalone denokv engine, [CI 47477097863](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47477097863) | Scoped virtual projection in the paired fixture. | Mira (GPT) |
| DiscordOASIS | Live public invite and guild identity pairs, [CI 49082736970](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49082736970) | Exact public names, foreign guild rejection and field projection passed | Mira (GPT) |
| DragonflyOASIS | Yes | Dragonfly virtual projection, [CI 47475131622](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47475131622) | Mira (GPT) |
| DruidOASIS | Apache Druid, [CI 47482925280](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47482925280) | Scoped virtual projection in the paired fixture. | Mira (GPT) |
| DuckDBOASIS | Yes | Declared | Mira (GPT) |
| DuneAnalyticsOASIS | Native query results require a Dune API key and approved saved query IDs. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#authorized-native-analytics-and-privy-teaching-access-for-web4-cql) | Hosted projection awaits the native fixture. | Mira (GPT) |
| DynamoDBOASIS | DynamoDB Local, [CI 46559968922](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46559968922) | Scoped virtual projection in the paired fixture. | Mira (GPT) |
| EASOASIS | Verified batch | Verified batch | Mira (GPT) |
| ENSOASIS | Verified batch | Verified batch | Mira (GPT) |
| ENSOffchainOASIS | Verified batch | Verified batch | Mira (GPT) |
| EOSIOOASIS | Verified batch | Verified batch | Mira (GPT) |
| EclipseOASIS | Verified batch | Verified batch | Mira (GPT) |
| EdgeSQLiteOASIS | Excluded: internal Edge sync journal | Excluded: internal Edge sync journal | Mira (GPT) |
| EigenLayerOASIS | Verified batch | Verified batch | Mira (GPT) |
| ElasticsearchOASIS | Elasticsearch, [CI 46684674341](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46684674341) | Scoped virtual projection in the paired fixture. | Mira (GPT) |
| ElrondOASIS | Verified batch | Verified batch | Mira (GPT) |
| EspressoSystemsOASIS | [Live mainnet CI 49075938949](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49075938949) | Exact header paging, reported finalized Ethereum anchor and virtual projection | Mira (GPT) |
| EthereumOASIS | Anvil finalized contract logs, [CI 47477603554](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47477603554) | Scoped virtual projection in the paired fixture. | Mira (GPT) |
| FantomOASIS | Verified batch | Verified batch | Mira (GPT) |
| FarcasterOASIS | Verified batch | Verified batch | Mira (GPT) |
| FastlyOASIS | Official Viceroy 0.22.0 Compute KV, [CI 49083293231](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49083293231) | Exact caller keys, scoped projection and native authorization checks passed | Mira (GPT) |
| FaunaOASIS | Verified batch | Verified batch | Mira (GPT) |
| FhenixOASIS | [Live CoFHE CI 49076553643](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49076553643) | Exact Task Manager reads on three chains and finalized block field projection | Mira (GPT) |
| FilecoinOASIS | Verified batch | Verified batch | Mira (GPT) |
| FirebaseOASIS | Firebase Realtime Database emulator, [CI 46851135380](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46851135380) | Scoped virtual projection in the paired fixture. | Mira (GPT) |
| FlowOASIS | Verified batch | Verified batch | Mira (GPT) |
| FlyIOOASIS | Yes | Inherited | Mira (GPT) |
| GOMapOASIS | Excluded: map rendering and public routing/search | Excluded: map rendering and public routing/search | Mira (GPT) |
| GUNOASIS | Verified batch | Verified batch | Mira (GPT) |
| GaladrielOASIS | Excluded. OASIS removed the retired devnet provider in [PR 554](https://github.com/NextGenSoftwareUK/OASIS/pull/554) after David approved retirement. [Official Galadriel L1 archive](https://github.com/galadriel-archive/contracts) | Excluded for the retired devnet provider | Mira (GPT) |
| GarnetOASIS | Yes | Garnet virtual projection, [CI 47475131622](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47475131622) | Mira (GPT) |
| GelatoNetworkOASIS | Finalized Ink blocks from Gelato’s public RPC, [CI 49087674519](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49087674519) | Native chain identity, scoped paging and projection passed | Mira (GPT) |
| GitcoinPassportOASIS | Official Human Passport Optimism score schema, [CI 49079907678](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49079907678) | Real score values, typed decimal scale, scorer projection and foreign schema rejection passed | Mira (GPT) |
| GoldskyOASIS | Verified batch | Verified batch | Mira (GPT) |
| GoogleCloudOASIS | Yes | Declared | Mira (GPT) |
| GoogleMapsOASIS | Live routes and places require a billing-enabled Google test project and restricted API key. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#google-maps-and-here-api-keys-for-the-map-providers) | Hosted projection awaits the native fixture. | Mira (GPT) |
| HEREMapsOASIS | Live routing and search require an authorized HERE application key. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#google-maps-and-here-api-keys-for-the-map-providers) | Hosted projection awaits the native fixture. | Mira (GPT) |
| HashgraphOASIS | Verified batch | Verified batch | Mira (GPT) |
| HoloOASIS | Signed caller-owned public holon import via the trusted app origin registered. Live CI pending. | Exact public record projection requires the app read capability and native CI | Mira (GPT) |
| HoloOASIS.Desktop | Excluded: canonical HoloOASIS compatibility wrapper | Excluded: same Holochain conductor data | Mira (GPT) |
| HoloOASIS.Edge | Excluded: Edge domain replication target | Excluded: Edge domain replication target | Mira (GPT) |
| HoloOASIS.Unity | Excluded: canonical HoloOASIS Unity host wrapper | Excluded: same Holochain conductor data | Mira (GPT) |
| HolonymOASIS | Production Human ID Optimism attestations, [CI 49081468823](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49081468823) | Exact schema, foreign issuer rejection and field projection passed | Mira (GPT) |
| HyperlaneOASIS | Verified batch | Verified batch | Mira (GPT) |
| IPFSOASIS | Yes | Kubo virtual projection, [CI 47475706053](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47475706053) | Mira (GPT) |
| ImmutableZkEVMOASIS | Verified batch | Verified batch | Mira (GPT) |
| InfluxDBOASIS | InfluxDB, [CI 46713323774](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46713323774) | Scoped virtual projection in the paired fixture. | Mira (GPT) |
| InfuraOASIS | Ethereum native reads require a dedicated Infura project. The IPFS service has retired. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#infura-native-web4-cql-access-after-the-ipfs-sunset) | Hosted projection awaits the native fixture. | Mira (GPT) |
| IntelOpenVINOOASIS | Excluded: inference runtime | Excluded: runtime version metadata only | Mira (GPT) |
| KeyDBOASIS | Yes | KeyDB virtual projection, [CI 47475131622](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47475131622) | Mira (GPT) |
| LanceDBOASIS | Configured embedded application-table import passed in [CI 48965578637](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/48965578637). Managed scope remains open. | Embedded projection passed. Managed fixture is in ACTIONS-FOR-DAVID.md. | Mira (GPT) |
| LayerZeroOASIS | Verified batch | Verified batch | Mira (GPT) |
| LayerZeroV2OASIS | Verified batch | Verified batch | Mira (GPT) |
| LensOASIS | Verified batch | Verified batch | Mira (GPT) |
| LensV2OASIS | Verified batch | Verified batch | Mira (GPT) |
| LineaOASIS | Verified batch | Verified batch | Mira (GPT) |
| LitProtocolOASIS | [Live Base CI 49072443476](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49072443476) | Finalized Chipotle deployment metadata, scoped paging and contract-role projection | Mira (GPT) |
| LitestreamOASIS | real SQLite files, [CI 47473060420](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47473060420) | Scoped virtual projection in the paired fixture. | Mira (GPT) |
| LivepeerOASIS | Caller-selected Arbitrum orchestrators, [CI 49078220199](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49078220199) | Finalized BondingManager activity, scoped paging and field projection passed | Mira (GPT) |
| LocalFileOASIS | real JSON files, [CI 47473060411](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47473060411) | Scoped virtual projection in the paired fixture. | Mira (GPT) |
| LoomOASIS | Authenticated native `read_loom` metadata requires a dedicated Atlassian-linked workspace and owned fixtures. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#loom-read-fixture-2026-12-05--track-4-native-metadata-access-mira-gpt) | Hosted projection awaits the native fixture. | Mira (GPT) |
| MapLibreOASIS | Excluded: map rendering, routing and place search | Excluded: map rendering, routing and place search | Mira (GPT) |
| MapboxOASIS | The Styles API requires an authorized public token with `styles:read`. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#authorized-mapbox-teaching-styles-for-web4-cql) | Hosted projection awaits the native fixture. | Mira (GPT) |
| MarqoOASIS | Verified batch | Verified batch | Mira (GPT) |
| MatrixOASIS | Synapse server, [CI 47476559090](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47476559090) | Scoped virtual projection in the paired fixture. | Mira (GPT) |
| MeilisearchOASIS | Meilisearch, [CI 46848300390](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46848300390) | Scoped virtual projection in the paired fixture. | Mira (GPT) |
| MemcachedOASIS | Memcached, [CI 47478661745](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47478661745) | Scoped virtual projection in the paired fixture. | Mira (GPT) |
| MidenOASIS | [Live testnet CI 49075612795](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49075612795) | Exact native header paging, expected genesis commitment and virtual projection | Mira (GPT) |
| MilvusOASIS | Milvus, [CI 46848299831](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46848299831) | Scoped virtual projection in the paired fixture. | Mira (GPT) |
| MinIOOASIS | Yes | Inherited | Mira (GPT) |
| MonadOASIS | Verified batch | Verified batch | Mira (GPT) |
| MongoDBOASIS | Yes | Declared | Mira (GPT) |
| MoralisOASIS | The Data API requires a protected Moralis API key and an approved catalogue. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#authorized-native-analytics-and-privy-teaching-access-for-web4-cql) | Hosted projection awaits the native fixture. | Mira (GPT) |
| MoralisStreamsOASIS | Streams requires an isolated project, read access and approved stream IDs. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#authorized-native-analytics-and-privy-teaching-access-for-web4-cql) | Hosted projection awaits the native fixture. | Mira (GPT) |
| MotherDuckOASIS | Managed reads require the dedicated MotherDuck database and reader token. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#hosted-only-providers-accounts-needed-for-native-storage-tests-cloud-hyperdrive-a-2026-11-25) | Hosted projection awaits the native fixture. | Mira (GPT) |
| NATSJetStreamOASIS | Yes | Declared | Mira (GPT) |
| NEAROASIS | Verified batch | Verified batch | Mira (GPT) |
| NansenOASIS | The native API requires an entitled key and approved request allocation. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#authorized-native-analytics-and-privy-teaching-access-for-web4-cql) | Hosted projection awaits the native fixture. | Mira (GPT) |
| Neo4jOASIS | Yes | Declared | Mira (GPT) |
| Neo4jOASIS.Aura | Uses the canonical Neo4jOASIS identity. Separate registration excluded. [Neo4j .NET driver connection guide](https://neo4j.com/docs/dotnet-manual/current/connect/) | Inherited through canonical Neo4jOASIS. Hosted acceptance open. | Mira (GPT) |
| Neo4jOASIS2 | Canonical Neo4j registration | Inherited | Mira (GPT) |
| NeonOASIS | Yes | Inherited | Mira (GPT) |
| NetlifyBlobsOASIS | Yes | Declared | Mira (GPT) |
| NianticLightshipOASIS | Excluded: retired Unity Maps SDK and endpoints | Excluded: retired Unity Maps SDK and endpoints | Mira (GPT) |
| NileOASIS | Yes | Inherited | Mira (GPT) |
| NostrOASIS | real relay, [CI 47475666980](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47475666980) | Scoped virtual projection in the paired fixture. | Mira (GPT) |
| ONION-Protocol | Caller-owned encrypted record import over the host Tor listener registered. [CI 49089324634](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49089324634) queued. | Exact key and value projection pending Tor and OrbitDB CI | Mira (GPT) |
| OpenSearchOASIS | OpenSearch, [CI 46684674341](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46684674341) | Scoped virtual projection in the paired fixture. | Mira (GPT) |
| OpenZeppelinDefenderOASIS | Excluded: retired hosted operations API | Excluded: retired hosted operations API | Mira (GPT) |
| OptimismOASIS | Anvil Optimism fixture, [CI 47481260695](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47481260695) | Scoped virtual projection in the paired fixture. | Mira (GPT) |
| OracleDBOASIS | Oracle Free, [CI 46575632556](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46575632556) | Scoped virtual projection in the paired fixture. | Mira (GPT) |
| OracleObjectStorageOASIS | Anonymous public object metadata, [CI 49084056139](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49084056139) | Exact object identity, metadata and scoped projection passed | Mira (GPT) |
| OrbitDBOASIS | Owned OrbitDB + Helia, [CI 49079042118](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49079042118) | Restart persistence, prefix-scoped paging, address and token rejection, and string projection passed | Mira (GPT) |
| OrionProtocolOASIS | Finalized historical Ethereum Exchange settlements, [CI 49085481967](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49085481967). Hosted market data returns HTTP 521 and remains in ACTIONS-FOR-DAVID. | Exact transaction log, ABI values and scoped projection passed | Mira (GPT) |
| PLANOASIS | The shipping configuration has no confirmed API contract. A documented native test backend or roster decision is pending. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#planoasis-what-is-the-plan-backend-cloud-hyperdrive-a-2026-11-25) | Hosted projection awaits the native fixture. | Mira (GPT) |
| PgVectorOASIS | PostgreSQL with pgvector, [CI 46660510299](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46660510299) | Scoped virtual projection in the paired fixture. | Mira (GPT) |
| PimlicoOASIS | [Live bundler CI 49073211993](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49073211993) | Exact chain paging and ERC-4337 EntryPoint field projection | Mira (GPT) |
| PinataOASIS | Live raw blocks, [CI 49079367858](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49079367858) | CIDv0 and CIDv1 digest verification, paging and metadata projection passed | Mira (GPT) |
| PineconeOASIS | Pinecone Local, [CI 46848299862](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46848299862) | Scoped virtual projection in the paired fixture. | Mira (GPT) |
| PinotOASIS | Verified batch | Verified batch | Mira (GPT) |
| PlanetScaleOASIS | MySQL and MariaDB fixture engines, [CI 46555391331](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46555391331) | Scoped virtual projection in the paired fixture. | Mira (GPT) |
| PocketBaseOASIS | PocketBase, [CI 46662355711](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46662355711) | Scoped virtual projection in the paired fixture. | Mira (GPT) |
| PolkadotOASIS | Verified batch | Verified batch | Mira (GPT) |
| PolybaseOASIS | Verified batch | Verified batch | Mira (GPT) |
| PolygonIDOASIS | [Live CI 49070947006](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49070947006) | Commit-pinned iden3 schemas and verified digest projection | Mira (GPT) |
| PolygonOASIS | Verified batch | Verified batch | Mira (GPT) |
| PostgreSQLOASIS | PostgreSQL, [CI 46410216371](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46410216371) | Scoped virtual projection in the paired fixture. | Mira (GPT) |
| PouchDBOASIS | pouchdb-server, [CI 46668943568](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46668943568) | pouchdb-server virtual mapping, [CI 46668998819](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46668998819) | Mira (GPT) |
| PrivyOASIS | Identity reads require an authorized test app and fixture identity IDs. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#authorized-native-analytics-and-privy-teaching-access-for-web4-cql) | Hosted projection awaits the native fixture. | Mira (GPT) |
| PrivyServerWalletsOASIS | Server wallet reads require an authorized test app and fixture wallet IDs. [Owner action](../Release%20and%20Status/ACTIONS-FOR-DAVID.md#authorized-native-analytics-and-privy-teaching-access-for-web4-cql) | Hosted projection awaits the native fixture. | Mira (GPT) |
| ProofOfHumanityOASIS | Verified batch | Verified batch | Mira (GPT) |
| ProviderNameOASIS | Excluded: provider template | Excluded: provider template | Mira (GPT) |
| PushProtocolOASIS | Verified batch | Verified batch | Mira (GPT) |
| QdrantOASIS | Qdrant, [CI 46691004933](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46691004933) | Scoped virtual projection in the paired fixture. | Mira (GPT) |
| QuestDBOASIS | QuestDB, [CI 46701619146](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46701619146) | Scoped virtual projection in the paired fixture. | Mira (GPT) |
| QuickNodeOASIS | Public finalized Solana account metadata registered. Live [CI 49086120934](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49086120934) failed and needs diagnosis. | Caller-selected account projection pending CI | Mira (GPT) |
| RadixOASIS | Verified batch | Verified batch | Mira (GPT) |
| RavenDBOASIS | RavenDB, [CI 46851135386](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46851135386) | Scoped virtual projection in the paired fixture. | Mira (GPT) |
| ReadyPlayerMeOASIS | Excluded: retired hosted API | Excluded | Mira (GPT) |
| ReclaimProtocolOASIS | Finalized verifier metadata on Base, Arbitrum and Polygon, [CI 49080667325](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49080667325) | Chain identity, verifier epoch, scoped paging and field projection passed | Mira (GPT) |
| RedisOASIS | Yes | Redis virtual projection, [CI 47475131622](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47475131622) | Mira (GPT) |
| RedshiftOASIS | Blocked on managed acceptance. No Redshift CI secret is listed. The owner action specifies the approved workgroup and scoped TLS connection. [Amazon Redshift connection guide](https://docs.aws.amazon.com/redshift/latest/mgmt/serverless-connecting.html) | Same workgroup fixture blocker | Mira (GPT) |
| ReservoirOASIS | Self-hosted Reservoir indexer, [CI 49076909919](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49076909919) | Collection discovery, token reads and mapped projection passed | Mira (GPT) |
| RitualOASIS | Finalized Ritual Chain blocks from the public chain RPC, [CI 49087674519](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49087674519) | Native chain identity, scoped paging and projection passed | Mira (GPT) |
| RoninOASIS | Verified batch | Verified batch | Mira (GPT) |
| RootstockOASIS | Verified batch | Verified batch | Mira (GPT) |
| SEEDSOASIS | Live Telos configuration table observations, [CI 49082544743](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49082544743) | Reviewed key paging, network check and observed-row field projection passed | Mira (GPT) |
| SOLANAOASIS | Yes | Declared | Mira (GPT) |
| SOLIDOASIS | Yes | Declared | Mira (GPT) |
| SQLLiteDBOASIS | Yes | Declared | Mira (GPT) |
| SQLServerDBOASIS | Yes | Declared | Mira (GPT) |
| SafeOASIS | Verified batch | Verified batch | Mira (GPT) |
| ScrollOASIS | Verified batch | Verified batch | Mira (GPT) |
| ScuttlebuttOASIS | Real ssb-db2 feed restart and read-only token, [CI 49082438258](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49082438258) | Persistent exact reads, deletion, feed mismatch and restricted-token projection passed | Mira (GPT) |
| ScyllaDBOASIS | ScyllaDB, [CI 46695782887](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46695782887) | Scoped virtual projection in the paired fixture. | Mira (GPT) |
| SeiOASIS | Verified batch | Verified batch | Mira (GPT) |
| SelfProtocolOASIS | Pinned Celo registry roots, [CI 49081190556](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49081190556) | Historic block identity, exact root and mapped projection passed | Mira (GPT) |
| SignProtocolOASIS | Verified batch | Verified batch | Mira (GPT) |
| SnowflakeOASIS | Blocked on managed acceptance. No Snowflake CI secret is listed. The owner action specifies the warehouse, restricted role and disposable fixture. [Snowflake .NET driver](https://docs.snowflake.com/en/developer-guide/dotnet/dotnet-driver) | Same warehouse fixture blocker | Mira (GPT) |
| SolrOASIS | Apache Solr, [CI 46677677503](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46677677503) | Scoped virtual projection in the paired fixture. | Mira (GPT) |
| StargateOASIS | [Live Scan CI 49076286110](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49076286110) | Exact Ethereum receiver scope, paging, projection and foreign receiver rejection | Mira (GPT) |
| StarknetOASIS | Verified batch | Verified batch | Mira (GPT) |
| StellarOASIS | Verified batch | Verified batch | Mira (GPT) |
| StoryProtocolOASIS | Verified batch | Verified batch | Mira (GPT) |
| SubqueryOASIS | Real Arbitrum dictionary matches, [CI 49081993834](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49081993834) | Correct paging through an empty height, chain identity and native field projection passed | Mira (GPT) |
| SuiOASIS | Verified batch | Verified batch | Mira (GPT) |
| SuiZkLoginOASIS | [Live CI 49070769755](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49070769755) | Mainnet authenticator issuer summaries, scoped paging and virtual field projection | Mira (GPT) |
| SupabaseOASIS | Yes | Declared | Mira (GPT) |
| SurrealDBOASIS | SurrealDB 2 and 3, [CI 46651839163](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46651839163) | Scoped virtual projection in the paired fixture. | Mira (GPT) |
| SynapseOASIS | Verified batch | Verified batch | Mira (GPT) |
| TONOASIS | Verified batch | Verified batch | Mira (GPT) |
| TRONOASIS | Verified batch | Verified batch | Mira (GPT) |
| TablelandOASIS | Tableland, [CI 47482597509](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47482597509) | Scoped virtual projection in the paired fixture. | Mira (GPT) |
| TelegramOASIS | Official widgets from two public channels, [CI 49082988861](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49082988861) | Exact post identities, UTC times, paging and field projection passed | Mira (GPT) |
| TelosOASIS | Verified batch | Verified batch | Mira (GPT) |
| TemporalOASIS | Verified batch | Verified batch | Mira (GPT) |
| TenderlyOASIS | Finalized Ink blocks from Tenderly’s public RPC, [CI 49087674519](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49087674519) | Native chain identity, scoped paging and projection passed | Mira (GPT) |
| TheGraphOASIS | Real reviewed Studio deployments, [CI 49082221801](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49082221801) | Exact deployment CID and indexed-block field projection passed | Mira (GPT) |
| TheSandboxOASIS | [Live Polygon CI 49071120678](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49071120678) | LAND, SAND and ASSET metadata import, scoped paging and token field projection | Mira (GPT) |
| ThreeFoldOASIS | Public mainnet Grid Proxy node metadata, [CI 49085717429](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49085717429) | Exact node identity, scoped paging and native projection passed | Mira (GPT) |
| TigrisOASIS | Yes | Declared | Mira (GPT) |
| TimescaleDBOASIS | TimescaleDB hypertables, [CI 46410216371](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46410216371) | Scoped virtual projection in the paired fixture. | Mira (GPT) |
| TursoOASIS | local libSQL engine, [CI 46583840591](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46583840591) | Scoped virtual projection in the paired fixture. | Mira (GPT) |
| TypesenseOASIS | Typesense, [CI 46848299941](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46848299941) | Scoped virtual projection in the paired fixture. | Mira (GPT) |
| UpstashOASIS | Yes | Declared | Mira (GPT) |
| UrbitOASIS | Verified batch | Verified batch | Mira (GPT) |
| ValKeyOASIS | Yes | Valkey virtual projection, [CI 47475131622](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47475131622) | Mira (GPT) |
| VercelKVOASIS | Yes | Declared | Mira (GPT) |
| WRLD3DOASIS | Blocked. Documented endpoints redirect to the vendor home page. Awaiting a maintained first-party indoor-map endpoint with an authorized fixture or a roster decision in ACTIONS-FOR-DAVID. [Official indoor-map REST documentation](https://github.com/wrld3d/wrld-indoor-maps-api) | Same native endpoint and fixture blocker | Mira (GPT) |
| WakuOASIS | Waku, [CI 47482925366](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47482925366) | Scoped virtual projection in the paired fixture. | Mira (GPT) |
| WeaviateOASIS | Weaviate, [CI 46848299767](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46848299767) | Scoped virtual projection in the paired fixture. | Mira (GPT) |
| Web3CoreOASIS | Excluded. Shared EVM contract client and native log reader used by chain providers. The project exposes no separate provider data source. [Official OASIS package guide](https://github.com/NextGenSoftwareUK/OASIS/blob/391d73f8097aac1c9eaf2cca9507a683541c6a38/Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS/README.md) | Mapping is provided by the concrete chain adapters | Mira (GPT) |
| WorldIDOASIS | [Live CI 49070769730](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49070769730) | Finalized World Chain protocols, scoped paging and virtual field projection | Mira (GPT) |
| WormholeOASIS | Verified batch | Verified batch | Mira (GPT) |
| XMTPOASIS | [Disposable native backend CI 49075793987](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49075793987) | Real SDK-created inbox identities, scoped paging and native field projection | Mira (GPT) |
| XRPLOASIS | Verified batch | Verified batch | Mira (GPT) |
| XataOASIS | Verified batch | Verified batch | Mira (GPT) |
| ZapperOASIS | Excluded. OASIS removed the legacy REST adapter in [PR 554](https://github.com/NextGenSoftwareUK/OASIS/pull/554) after David approved retirement. [Official Zapper v2 balance sunset announcement](https://medium.com/zapper-protocol/zapper-api-update-new-improved-endpoints-for-nfts-balances-d77372c6d264) | Excluded for the retired REST adapter | Mira (GPT) |
| ZcashOASIS | Verified batch | Verified batch | Mira (GPT) |
| ZeroDevOASIS | [Live Base CI 49074773737](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49074773737) | Exact Kernel deployment metadata, factory identity and virtual field projection | Mira (GPT) |
| ZillizOASIS | Zilliz identity on the Milvus engine, [CI 46848299831](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46848299831) | Scoped virtual projection in the paired fixture. | Mira (GPT) |
| ZkSyncOASIS | Verified batch | Verified batch | Mira (GPT) |
| ZkSyncSSOOASIS | Caller-owned current ZKsync OS ERC-7579 validator metadata registered. [CI 49088444409](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49088444409) failed during deploy and verification. Earlier Era fixture acceptance remains recorded in Track 9. | Caller-selected validator projection pending CI | Mira (GPT) |
| deBridgeOASIS | Verified batch | Verified batch | Mira (GPT) |
| zkPassOASIS | Signature-verified Sepolia attestations, [CI 49081333603](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49081333603) | Contract and schema checks, paging and real signature verification passed | Mira (GPT) |

- 2026-12-12 — Mira (GPT) retained the registered Algolia reader in the merge. The registry has 153 entries, including Algolia. The 152 entries in the verified batch exclude that pending live fixture. [Algolia CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/48967970076)

- 2026-12-12 — Mira (GPT) recorded the remaining BNB Chain fixture blocker. CI could not read the pinned finalized log source through the replacement RPC. The fixture needs an archive endpoint that serves the exact block and logs from the Actions runner. [Failed shared CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/48968420826)

- 2026-12-13 — Mira (GPT) implemented exact finalized Proof of Humanity registry imports and typed virtual mapping on Ethereum and Gnosis. The work branch contains live CI and the connection contract. Live acceptance is pending.

- 2026-12-13 — Mira (GPT) added Safe Ethereum factory import and typed virtual mapping for the v1.3.0 and v1.4.1 deployment event layouts. Two exact live fixture cases are pending in GitHub Actions.

- 2026-12-13 — Mira (GPT) added exact public Push Protocol channel import and typed virtual mapping through the guarded Push endpoint. Live validation is pending. Proof of Humanity and Safe test projects compile and both Web4 forms passed two focused checks. [Proof of Humanity form](https://github.com/NextGenSoftwareUK/Web4Site/commit/3951379f311d1064af6488d028b62717616da668) · [Safe form](https://github.com/NextGenSoftwareUK/Web4Site/commit/d81aada376027e36fc82a42a19347bcc905c5ee4)

- 2026-12-13 — Mira (GPT) confirmed the Development merge passed the BNB Chain and Base fixture, so the earlier archive blocker is resolved for the pinned deployment records. [Normal merge CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49068129387)
- 2026-12-13 — Mira (GPT) verified the Push Protocol Web4 form and saved mapping controls in two focused checks. The three new live qualifications are queued. [Push form](https://github.com/NextGenSoftwareUK/Web4Site/commit/bd07f850b265ed3235ee08352fc6cc9b28b47dec) · [Proof of Humanity CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49068333733) · [Safe CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49068649216) · [Push Protocol CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49068967613)

- 2026-12-13 — Mira (GPT) added the ENS off-chain native reader using the existing exact Web3.bio name client. The live paging and virtual projection fixture is pending. Registry checks for the preceding three new providers passed 4/4 after incorporating the shared Solr and SurrealDB build fixes.

- 2026-12-13 — Mira (GPT) verified exact Proof of Humanity finalized registry reads and virtual fields on Ethereum and Gnosis. [Live CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49068333733) · [Web4 form](https://github.com/NextGenSoftwareUK/Web4Site/commit/3951379f311d1064af6488d028b62717616da668)
- 2026-12-13 — Mira (GPT) verified finalized Safe factory deployments and typed proxy and singleton projections for v1.3.0 and v1.4.1. [Live CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49068649216) · [Web4 form](https://github.com/NextGenSoftwareUK/Web4Site/commit/d81aada376027e36fc82a42a19347bcc905c5ee4)
- 2026-12-13 — Mira (GPT) verified Push Protocol exact public Ethereum channel identities and virtual metadata projection. [Live CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49068967613) · [Web4 form](https://github.com/NextGenSoftwareUK/Web4Site/commit/bd07f850b265ed3235ee08352fc6cc9b28b47dec)
- 2026-12-13 — Mira (GPT) verified ENS off-chain exact public name profiles and scoped virtual projections. [Live CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49069624259) · [Web4 form](https://github.com/NextGenSoftwareUK/Web4Site/commit/23200f970696fa0e12683bce1511c8202d318ff6)
- 2026-12-13 — Mira (GPT) verified the 157-entry registry factory in four tests with zero skips. Normal API surface CI reports eleven missing HoloNET sandbox SDK methods on routes already present before the Track 4 merge. [API surface CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49068129350)

- 2026-12-13 — Mira (GPT) registered and verified seven new public source readers. WorldIDOASIS [CI 49070769730](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49070769730), SuiZkLoginOASIS [CI 49070769755](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49070769755), PolygonIDOASIS [CI 49070947006](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49070947006), TheSandboxOASIS [CI 49071120678](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49071120678), ChainlinkFunctionsOASIS [CI 49071450041](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49071450041), BiconomyOASIS [CI 49071696278](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49071696278), CloudinaryOASIS [CI 49071941875](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49071941875). The Web4 contract checks passed 2/2 after each addition. The staged Development and master batch preceding these seven remains limited to the four already verified providers.

- 2026-12-13 — Mira (GPT) recorded the Lit Chipotle Base receipt [49072443476](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49072443476). The seven preceding sources passed the consolidated 164-reader registry suite 4/4 with zero skips. Private build outputs and Web4 scratch files were removed.

- 2026-12-13 — Mira (GPT) published the first four-provider batch plus two cited exclusions and the WRLD owner action. Development 391d73f8097aac1c9eaf2cca9507a683541c6a38 and master 39d6b7e08cdedbb02edcaeb04c2be45da2d4c347. The follow-on eight providers have independent passing live receipts on the work branch.

- 2026-12-13 — Mira (GPT) fixed 11 missing HoloNET SDK routes in [WEB4 SDK 7d3b606bab](https://github.com/NextGenSoftwareUK/OASIS-API-Javascipt-Package-WEB4/commit/7d3b606bab030f8b2234de84a156c5e134e4140c). The normal OASIS API surface check passes locally with that SDK commit. The default-branch publication remains an owner action because it can release unpublished npm version 2.4.0. The SDK suite passed 21 tests and its optional full controller regeneration check reports existing Subscription route drift when enabled.

- 2026-12-13 — Mira (GPT) verified the consolidated 168-reader registry suite with 4/4 passed and zero skips, then removed the private test outputs. Miden subsequently passed its separate real testnet qualification. The XMTP and Reservoir workflow commands now explicitly include their fixture-tagged tests.

- 2026-12-13 — Mira (GPT) traced the normal pipeline NuGet audit failure in [CI 49073183572](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49073183572) to IdentityModel.Tokens resolving Microsoft.Bcl.Cryptography 10.0.2. The Core-scoped pin restores 10.0.16 for both Core targets and the KeyValueStorage consumer. Full pipeline acceptance is pending. [GHSA-jhxf-6qff-p2jg](https://github.com/advisories/GHSA-jhxf-6qff-p2jg)

- 2026-12-13 — Mira (GPT) added the pinned STAR WebUI projects to the root solutions after normal CI reported them as uncovered. The solution coverage check passed locally. Qdrant and Weaviate native tests now use dedicated engine jobs with an owned Mongo replica for federation. Hosted Weaviate remains in the owner action register.

- 2026-12-13 — Mira (GPT) verified the 179-reader registry snapshot at `d1d09ced9e` with 4/4 tests passed and zero skips, then removed its build and TRX artifacts. Human Passport passed its separate live Optimism qualification.

- 2026-12-13 — Mira (GPT) repaired the Security Scan, STAR solution coverage and Qdrant/Weaviate fixture routing failures exposed by [normal Development CI 49078248608](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49078248608). Core and KeyValueStorage restored the patched cryptography dependency. Local solution coverage passed. The dedicated vector and Mongo federation jobs passed in [Qdrant CI 49077678962](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49077678962) and [Weaviate CI 49077678957](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49077678957). Hosted Weaviate remains in the owner action register.

- 2026-12-13 — Mira (GPT) published nine earlier verified provider scopes and the two remaining normal CI fixes in Development `da130e53c9`, with documentation mirrored to master `d5edf21cfd`. The failed normal run `49083489315` identified eight `.gitmodules` branch declarations and SubscriptionLedger.ProtocolTests resolving Microsoft.Bcl.Cryptography 10.0.2. All eight gitlinks matched their live Development refs, and the targeted local restore selected 10.0.16.

- 2026-12-13 — Mira (GPT) registered exact finalized Cargo Gems transfers from the original Ethereum deployment. CI checks exact log IDs, lossless amounts, pagination, field projection, and rejection of another contract. The historical NFT catalogue remains an owner action. [Verified Cargo Gems contract](https://etherscan.io/address/0x30b1efb052205e6ca3c4888c3c50c5b339cc0602#code)

- 2026-12-13 — Mira (GPT) registered the public Ankr Celo endpoint for exact finalized block reads. Ethereum still returns JSON-RPC -32000 without a project key. [Ankr supported chains](https://www.ankr.com/docs/rpc-service/chains/chains-list/c-i/)

- 2026-12-13 — Mira (GPT) attached existing CI evidence to 52 provider rows. The row labels preserve virtual-only, emulator, and managed-service distinctions. Existing coverage totals and claims stand.
