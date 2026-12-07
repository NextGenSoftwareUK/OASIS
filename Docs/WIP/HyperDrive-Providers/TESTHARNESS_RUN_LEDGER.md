# Provider TestHarness run ledger

## Counts (2026-12-06, run 47619915290)

- **Full pass: 133/154 applicable** (run 47619915290 on 00b9462c, 2026-12-06, 186 harnesses; 15 new harnesses added since the 121/145 baseline). At least one save and one load each reported success, exit code 0, no failure text.
- Not applicable: 32 of 186 harnesses (non-storage providers per `PROVIDER_MATRIX.md`, and projects that test no provider).

The rules are in `Scripts/CI/run_testharnesses.py`, tested on real output by
`Scripts/CI/test_run_testharnesses.py`, which runs first in CI.

Every harness runs in CI (`.github/workflows/provider-testharness-run.yml`, `Scripts/CI/run_testharnesses.py`) against
backend containers on localhost; outbound traffic from the harness processes is rejected, so none can reach or write to a
real remote service.

## History

- Baseline run 46446747887 reported 26 passes. Several were false: that network setup hid connection failures that are
  reported when connections are rejected (for example Alchemy, Infura, Safe, Discord).
- Run 46455224248: backends added, 17 passes. EOSIO, Ethereum, Arbitrum and Solana now say "not activated" instead of
  throwing NullReferenceException.
- Run 46458796202: harnesses given a terminal and the backend settings they expect, 41 passes.
- Until commit 448233eb the `provider-testharness-build` gate only restored the harnesses and never compiled them.

- Run 46467332750: SQLite creates its default database directory and says why a graph write fails; TimescaleDB has its own
  database; correct configuration refusals and blocked public requests are no longer counted as errors.
- Run 46525951043: CockroachDB, MySQL (PlanetScale), SQL Server, SurrealDB and Memcached backends, 47 passes.
- Run 46532149098: Solr and Chroma stores provisioned to the providers' contracts, PostgreSQL given its own database, 50 passes.
- Runs 46536434296 to 46548148266: Neo4j, Azurite, RavenDB and Couchbase backends; Apollo server launcher fixed; five
  harness factories now take key and server-list settings and report why construction failed; 53 passes, 4 crashes.
- Run 46552861453: Couchbase passes (its harness now connects to 127.0.0.1, where the container is published), 55 passes.
- Runs 46556401142 and 46560055158: Redis-compatible servers (each on its own port) and Kubo with a throwaway record key per
  run; IPFS graph saves now activate first instead of failing with a null reference; 61 passes.
- **Correction (run 46568231234):** earlier counts up to 61 included false passes: a line starting `FAIL:` with no other
  error word was not detected. The classifier now detects it. No longer counted as passing: AkashOASIS, CassandraOASIS, GitcoinPassportOASIS, LensV2OASIS, LitProtocolOASIS, LivepeerOASIS, PrivyOASIS, StoryProtocolOASIS, TheGraphOASIS, WorldIDOASIS.
- The SQLite harness now sends a UTC deletion date and passes.

- **Second correction (run 46572166597):** 52 still counted harnesses that did nothing (commented out, banner only,
  "not activated", no output). Only explicit success now counts; those rows are `no-proof`.
- Run 46578129648: passes split into full pass and activation. MinIO bucket created, Cassandra contact points set and 53
  more harness factories accept key and server-list settings.
- Run 46582120752: IPFS and SQLite harnesses compare what they load with what they saved; LocalFile and MongoDB were
  already doing round trips with result lines the rule did not read. 40 full passes.
- Run 46589167700: 15 EVM harnesses run a real save and load round trip on a local Anvil chain; non-storage providers are excluded.
- Run 46596050781: Solana runs a real round trip on a local solana-test-validator (its gossip port moved off Chroma's 8000); 56 full passes.
- Run 46597268172: Avalanche runs its round trip on the local Anvil chain; 57 full passes.
- Run 46605774066: Stellar runs on a local quickstart network (58 full passes); a standalone XRPL ledger is started and funded.
- Run 46609667481: XRPL runs a real round trip on the standalone ledger; 59 full passes.
- Run 46615333019: Zcash runs a real round trip on a regtest node; 60 full passes.
- Run 46625059693: Aptos runs a real round trip on a local testnet (Weaviate moved to port 8087); 61 full passes.
- Run 46630226211: Sui runs a real round trip on a local network (MinIO moved to 9002); the Pinot harness no longer hits MinIO and Chroma on its default ports, so its earlier 403 was not a Pinot result. 62 full passes.
- Run 46639839872: Algorand runs a real round trip on LocalNet with its record application; 63 full passes.
- Run 46661087363: TON saves and loads in its writable local sandbox (the harness now creates it and runs the shared round trip); 64 full passes.
- Run 46666331415: Cosmos, Cardano and Starknet run in parallel per-chain jobs on local networks and all pass; 67 full passes.
- Run 46677517852: Turso (libsql server) and Nostr (local relay) pass; servers added for QuestDB, DynamoDB and Milvus too; 69 full passes.
- Run 46684780730: Milvus (collections provisioned) and DynamoDB Local pass; 71 full passes.
- Run 46698788471: QuestDB passes with its verified server version and tables provisioned; 72 full passes.
- Run 46713626970: Bitcoin runs a real round trip on a regtest node in its own job; 73 full passes.
- Run 46724579346: Miden runs a real round trip on a local network; Polkadot activates on its local contracts node (writes still blocked: needs activation before its preparation scope); 74 full passes.
- Run 46731466261: Polkadot saves and loads through the provider's record-storage preparation scope on a local contracts node; 75 full passes.
- Run 46741415180: Aztec runs a real round trip on a local network; the per-chain jobs now have an eight minute harness limit (Miden finishes its last step close to three); 76 full passes.
- Run 46751640758: The Mongo, Neo4j and COSMOSOASIS harnesses save and load for real instead of printing banners or counting random lookups; a TRON job exists but its deployment still fails; 79 full passes.
- Run 46774779791: TRON (waits for the node's first block), NEAR (local sandbox with the contract deployed) and Cardano (waits for the devnet to index funding) pass; the Miden stack restarts cleanly on its own intermittent bootstrap failure; 81 full passes.
- Run 46787748411: SOLID (local Community Solid Server), Celestia (local devnet), Redshift (Postgres emulator with getdate()) and GUN (local relay) pass; 85 full passes.
- Run 46801470120: OrbitDB (storage service), Marqo and Appwrite (self-hosted) and Pinot (provider waits for the uploaded segment to come online) pass; 89 full passes.
- Run 46816134307: EOSIO, Telos and SEEDS (local Antelope chain with the OASIS contract) and Eclipse (local Solana validator; its harness gets a 300 second limit because each write waits for a finalised transaction) pass; 93 full passes.
- Run 46832597815: Pinecone (Pinecone Local), Zilliz (against the local Milvus) and Upstash (serverless-redis-http over its own Redis; the provider now sends plain application/json) pass, and RedisOASIS passes again now that Upstash no longer shares its database; 96 full passes.
- Run 46844800224: Azure Cosmos DB (Linux emulator, its published well-known key) passes; Bitcoin recovered after Esplora needed longer to index; 97 full passes.
- Run 46855240641: Druid (local cluster once a broker answers SQL), AWS (DynamoDB Local; the harness now reads its settings from the environment), Neon (local Postgres), Matrix (Synapse), Ceramic (ceramic-one fixture) and OracleDB (Oracle Free) pass; 103 full passes.
- Run 46870314667: BNB Chain (local Anvil), Arweave (arlocal), Neo4j Aura (local Neo4j; the harness is now a real round trip), Scuttlebutt, PocketBase and Supabase (PostgREST behind an nginx gateway) pass; the Antelope job waits for the contract to confirm before the harness runs, which fixed a Telos race; 109 full passes.
- Run 46877792356: Firebase (Realtime Database emulator, addressed by namespace) and BlockStack (local Gaia hub) pass; 111 full passes.
- Run 46890038759: Tableland (local Hardhat chain and validator on Node 20) and Urbit (offline fake ship ~zod) pass; NEAR failed once with a broken pipe in the previous run and passed again here; 113 full passes.
- Run 46896567242: Radix passes against a local Babylon network (its harness now runs the local storage test whenever the network is configured and prints PASS and FAIL lines); 114 full passes.
- Run 46902062341: Filecoin passes against a local Lotus FEVM devnet with the Web3Core storage contracts deployed; 115 full passes.
- Run 46933596863: Elrond (MultiversX chain simulator), Web3Core (its xUnit-only harness is now a console round trip through the shared EVM base provider) and Google Cloud (Storage via fake-gcs-server, which the provider now selects explicitly from STORAGE_EMULATOR_HOST, and Firestore via its emulator on Java 21) pass. BigQuery's own emulator rejects the provider's MERGE (a type check real BigQuery does not apply to these STRING parameters), so BigQuery stays on the accounts list. 118 full passes.
- Run 46946249969: Hashgraph passes against the Hiero local node with the OASIS storage contract deployed. Container starts now retry image pulls, after a GHCR outage failed Garnet, Turso, Pinecone and Convex in the previous run. ThreeFold is marked as being rewritten against real ThreeFold infrastructure. 119 full passes.

## Open work, in order

Local networks in the main run job: Anvil (EVM chains and Avalanche), Solana (also EclipseOASIS), Stellar, XRPL,
Zcash, Aptos, Sui, Algorand and the TON sandbox, plus the local backend containers (Zilliz runs against the Milvus
container; Upstash against serverless-redis-http over its own Redis). Cosmos, Cardano, Starknet, Bitcoin, Polkadot,
Miden, Aztec, TRON, NEAR, SOLID (Community Solid Server), Celestia (local devnet), GUN (local relay), OrbitDB
(storage service), Pinot, Marqo, Appwrite (self-hosted), Pinecone (Pinecone Local), Azure Cosmos DB (Linux
emulator), Druid (local cluster), BNB Chain (Anvil), Arweave (arlocal), Neo4j Aura (local Neo4j), Scuttlebutt, Matrix (Synapse), Ceramic, PocketBase, OracleDB (Oracle Free), Supabase (PostgREST behind nginx), Firebase (Realtime Database emulator), BlockStack (local Gaia hub), Tableland (local Hardhat and validator on Node 20), Urbit (offline fake ship), Radix (local Babylon network), Filecoin (local Lotus FEVM devnet), Elrond (MultiversX chain simulator), Google Cloud (fake-gcs-server and the Firestore emulator), Hashgraph (Hiero local node) and EOSIO, Telos and SEEDS (local Antelope chain) run in their own parallel jobs,
whose results replace the main job rows (`Scripts/CI/chains/`, `Scripts/CI/merge_harness_results.py`); add further
chains there. A harness whose chain finalises slowly gets its own limit with `HARNESS_TIMEOUT_<NAME>`. Every chain
or server with a local fixture in the repository now runs.

1. `no-round-trip`, `no-proof`, `errors-reported`, `crash` and `timeout` rows: see the table. They need a server
   or an account (PLAN network API, BlueSky, Snowflake, Moralis) or are not storage providers.
2. Candidates for a further local fixture: HoloOASIS (needs a Linux Holochain conductor provisioned before egress is
   blocked). ThreeFoldOASIS: provider being rewritten against real ThreeFold infrastructure (it calls an OASIS-shaped
   REST API that no ThreeFold product serves), so it is not an account item. BigQueryOASIS: the goccy emulator rejects
   the provider MERGE with a type error although its schema and parameters are all STRING (an emulator limitation), so
   it needs a real BigQuery account.
3. Rows that need accounts or keys: `HARNESS-PROVIDER-ACCOUNTS-2026-12-01` and `PROVIDER-API-KEYS-2026-11-30` in
   ACTIONS-FOR-DAVID.
4. Fhenix, Ronin and ImmutableZkEVM have no TestHarness project.
5. The legacy (V1) `EthereumOASIS` and `ArbitrumOASIS` constructors use an older contract layout and are not covered;
   their harness round trips use the HyperDrive V2 `_Web3Core` providers.

## Summary

| Status | Count | Meaning |
|---|---|---|
| pass | 119 | Full pass |
| no-round-trip | 1 | Reported success, but not both a save and a load |
| no-proof | 0 | Exit 0 and no failure text, but nothing shows an operation succeeded |
| errors-reported | 2 | Ran, but reported an error |
| crash | 1 | Non-zero exit or unhandled exception |
| needs-config | 4 | Stops for missing configuration or credentials |
| needs-backend | 17 | Cannot reach a server: a public service (blocked on purpose) or a backend not started |
| timeout | 1 | Did not finish in 45 s |
| not-applicable | 27 | Non-storage provider (per PROVIDER_MATRIX.md) or not a provider; excluded from the total |

## Harnesses

| Harness | Status | Activates | Exit | First error or last output line |
|---|---|---|---|---|
| AbstractOASIS | pass | yes | 0 |  |
| AlgorandOASIS | pass | yes | 0 |  |
| AppwriteOASIS | pass | yes | 0 |  |
| AptosOASIS | pass | yes | 0 |  |
| ArangoDBOASIS | pass | yes | 0 |  |
| ArbitrumOASIS | pass | yes | 0 |  |
| ArcadeDBOASIS | pass | yes | 0 |  |
| ArweaveOASIS | pass | yes | 0 |  |
| AvalancheOASIS | pass | yes | 0 |  |
| AWSOASIS | pass | yes | 0 |  |
| AztecOASIS | pass | yes | 0 |  |
| AzureCosmosDBOASIS | pass | yes | 0 |  |
| AzureStorageOASIS | pass | yes | 0 |  |
| BasechainOASIS | pass | yes | 0 |  |
| BaseOASIS | pass | yes | 0 |  |
| BerachainOASIS | pass | yes | 0 |  |
| BitcoinOASIS | pass | yes | 0 |  |
| BlockStackOASIS | pass | yes | 0 |  |
| BNBChainOASIS | pass | yes | 0 |  |
| CardanoOASIS | pass | yes | 0 |  |
| CassandraOASIS | pass | yes | 0 |  |
| CelestiaOASIS | pass | yes | 0 |  |
| CeramicOASIS | pass | yes | 0 |  |
| ChromaOASIS | pass | yes | 0 |  |
| ClickHouseOASIS | pass | yes | 0 |  |
| CockroachDBOASIS | pass | yes | 0 |  |
| CosmosBlockChainOASIS | pass | yes | 0 |  |
| COSMOSOASIS | pass | yes | 0 |  |
| CouchbaseOASIS | pass | yes | 0 |  |
| CouchDBOASIS | pass | yes | 0 |  |
| DragonflyOASIS | pass | yes | 0 |  |
| DruidOASIS | pass | yes | 0 |  |
| DuckDBOASIS | pass | yes | 0 |  |
| DynamoDBOASIS | pass | yes | 0 |  |
| EclipseOASIS | pass | yes | 0 |  |
| ElasticsearchOASIS | pass | yes | 0 |  |
| ElrondOASIS | pass | yes | 0 |  |
| EOSIOOASIS | pass | yes | 0 |  |
| EthereumOASIS | pass | yes | 0 |  |
| FantomOASIS | pass | yes | 0 |  |
| FilecoinOASIS | pass | yes | 0 |  |
| FirebaseOASIS | pass | yes | 0 |  |
| GarnetOASIS | pass | yes | 0 |  |
| GoogleCloudOASIS | pass | yes | 0 |  |
| GUNOASIS | pass | yes | 0 |  |
| HashgraphOASIS | pass | yes | 0 |  |
| InfluxDBOASIS | pass | yes | 0 |  |
| IPFSOASIS | pass | yes | 0 |  |
| KeyDBOASIS | pass | yes | 0 |  |
| LineaOASIS | pass | yes | 0 |  |
| LitestreamOASIS | pass | yes | 0 |  |
| LocalFileOASIS | pass | yes | 0 |  |
| MarqoOASIS | pass | yes | 0 |  |
| MatrixOASIS | pass | yes | 0 |  |
| MeilisearchOASIS | pass | yes | 0 |  |
| MemcachedOASIS | pass | yes | 0 |  |
| MidenOASIS | pass | yes | 0 |  |
| MilvusOASIS | pass | yes | 0 |  |
| MinIOOASIS | pass | yes | 0 |  |
| MonadOASIS | pass | yes | 0 |  |
| MongoDBOASIS | pass | yes | 0 |  |
| MongoOASIS | pass | yes | 0 |  |
| NEAROASIS | pass | yes | 0 |  |
| Neo4jOASIS | pass | yes | 0 |  |
| Neo4jOASIS.Aura | pass | yes | 0 |  |
| Neo4jOASIS2 | pass | yes | 0 |  |
| NeonOASIS | pass | yes | 0 |  |
| NostrOASIS | pass | yes | 0 |  |
| OpenSearchOASIS | pass | yes | 0 |  |
| OptimismOASIS | pass | yes | 0 |  |
| OracleDBOASIS | pass | yes | 0 |  |
| OrbitDBOASIS | pass | yes | 0 |  |
| PgVectorOASIS | pass | yes | 0 |  |
| PineconeOASIS | pass | yes | 0 |  |
| PinotOASIS | pass | yes | 0 |  |
| PlanetScaleOASIS | pass | yes | 0 |  |
| PocketBaseOASIS | pass | yes | 0 |  |
| PolkadotOASIS | pass | yes | 0 |  |
| PolygonOASIS | pass | yes | 0 |  |
| PostgreSQLOASIS | pass | yes | 0 |  |
| PouchDBOASIS | pass | yes | 0 |  |
| QdrantOASIS | pass | yes | 0 |  |
| QuestDBOASIS | pass | yes | 0 |  |
| RadixOASIS | pass | yes | 0 |  |
| RavenDBOASIS | pass | yes | 0 |  |
| RedisOASIS | pass | yes | 0 |  |
| RedshiftOASIS | pass | yes | 0 |  |
| RootstockOASIS | pass | yes | 0 |  |
| ScrollOASIS | pass | yes | 0 |  |
| ScuttlebuttOASIS | pass | yes | 0 |  |
| ScyllaDBOASIS | pass | yes | 0 |  |
| SEEDSOASIS | pass | yes | 0 |  |
| SeiOASIS | pass | yes | 0 |  |
| SOLANAOASIS | pass | yes | 0 |  |
| SOLIDOASIS | pass | yes | 0 |  |
| SolrOASIS | pass | yes | 0 |  |
| SQLLiteDBOASIS | pass | yes | 0 |  |
| SQLServerDBOASIS | pass | yes | 0 |  |
| StarknetOASIS | pass | yes | 0 |  |
| StellarOASIS | pass | yes | 0 |  |
| SuiOASIS | pass | yes | 0 |  |
| SupabaseOASIS | pass | yes | 0 |  |
| SurrealDBOASIS | pass | yes | 0 |  |
| TablelandOASIS | pass | yes | 0 |  |
| TelosOASIS | pass | yes | 0 |  |
| TimescaleDBOASIS | pass | yes | 0 |  |
| TONOASIS | pass | yes | 0 |  |
| TRONOASIS | pass | yes | 0 |  |
| TursoOASIS | pass | yes | 0 |  |
| TypesenseOASIS | pass | yes | 0 |  |
| UpstashOASIS | pass | yes | 0 |  |
| UrbitOASIS | pass | yes | 0 |  |
| ValKeyOASIS | pass | yes | 0 |  |
| WeaviateOASIS | pass | yes | 0 |  |
| Web3CoreOASIS | pass | yes | 0 |  |
| XRPLOASIS | pass | yes | 0 |  |
| ZcashOASIS | pass | yes | 0 |  |
| ZillizOASIS | pass | yes | 0 |  |
| ZkSyncOASIS | pass | yes | 0 |  |
| PLANOASIS | no-round-trip | yes | 0 | Press any key to exit... |
| BigQueryOASIS | errors-reported | yes | 0 | FAIL Save: BigQuery record save failed; inspect its original outcome before replay. \| cause: The service bigquery has thrown an exception. No HttpStat |
| MoralisDBOASIS | errors-reported | no | 0 | Error: Moralis API activation failed. |
| BlueSkyOASIS | crash | no | 1 | usage: save <guid> <name> \| load <guid> \| delete <guid> \| post <text> |
| ConvexOASIS | needs-config | no | -6 | Unhandled exception. System.InvalidOperationException: Set CONVEXOASIS_DEPLOYMENTURL and CONVEXOASIS_DEPLOYKEY for the disposable Convex test deployme |
| ONION-Protocol | needs-config | no | -6 | Unhandled exception. System.InvalidOperationException: ONION_SERVICE_URL is required. |
| TelegramOASIS | needs-config | no | 0 | ❌ Test harness error: TELEGRAM_BOT_TOKEN is required. |
| ThreeFoldOASIS | needs-config | no | 0 | ❌ Error in ThreeFold Provider Test Harness: ThreeFold QSS connection string is required. (Parameter 'connectionString') |
| AlgoliaOASIS | needs-backend | no | 0 | FAIL: AlgoliaOASIS: Error activating — Name or service not known (appid-dsn.algolia.net:443) |
| CloudflareD1OASIS | needs-backend | no | 0 | FAIL  activate: CloudflareD1OASIS could not reach its store: Network is unreachable (api.cloudflare.com:443) |
| CloudflareOASIS | needs-backend | no | 0 | FAIL  activate: CloudflareOASIS could not reach its store: Network is unreachable (api.cloudflare.com:443) |
| CloudinaryOASIS | needs-backend | no | 0 | FAIL: CloudinaryOASIS: Error activating — Connection refused (api.cloudinary.com:443) |
| DatabricksOASIS | needs-backend | no | 0 | FAIL: DatabricksOASIS: ActivateProviderAsync failed: Name or service not known (dbc-abc.cloud.databricks.com:443) |
| DiscordOASIS | needs-backend | no | 0 | FAIL  activate: Connection refused (discord.com:443) |
| FarcasterOASIS | needs-backend | no | 0 | FAIL  activate: FarcasterOASIS: Error activating provider: Connection refused (api.neynar.com:443) |
| FaunaOASIS | needs-backend | no | 0 | FAIL  activate: FaunaOASIS: Error activating — Name or service not known (db.fauna.com:443) |
| HoloOASIS | needs-backend | no | 0 | Error in HoloNETClient.StartConductor method.. Error Details: System.Net.Http.HttpRequestException: Connection refused (github.com:443) |
| LanceDBOASIS | needs-backend | no | 0 | FAIL: LanceDBOASIS could not reach its store: Name or service not known (db.lancedb.com:443) |
| LensOASIS | needs-backend | no | 0 | FAIL  activate: LensOASIS: Error activating provider: Network is unreachable (api.lens.xyz:443) |
| LensV2OASIS | needs-backend | no | 0 | FAIL  activate: Name or service not known (api-v2.lens.dev:443) |
| LoomOASIS | needs-backend | no | 0 | FAIL  activate: LoomOASIS: Error activating provider: Name or service not known (api.loom.com:443) |
| MotherDuckOASIS | needs-backend | no | 0 | FAIL: DuckDBOASIS: ActivateProviderAsync failed: DuckDBOpen failed: IO Error: Failed to download extension "motherduck" at URL "http://extensions.duck |
| PolybaseOASIS | needs-backend | no | 0 | FAIL  activate: Connection refused (testnet.polybase.xyz:443) |
| StoryProtocolOASIS | needs-backend | no | 0 | FAIL  activate: Name or service not known (api.storyprotocol.xyz:443) |
| XataOASIS | needs-backend | no | 0 | FAIL: XataOASIS: ActivateProviderAsync failed: Name or service not known (workspace.region.xata.sh:443) |
| SnowflakeOASIS | timeout | no | timeout | --- Provider Activation --- |
| ActivityPubOASIS | not-applicable | no | 0 | ❌ Activation failed: Error activating ActivityPub provider: Network is unreachable (mastodon.social:443) |
| AkashOASIS | not-applicable | no | 0 | FAIL  activate: Name or service not known (api.akash.network:443) |
| AlchemyOASIS | not-applicable | no | 0 | FAIL  activate: Connection refused (eth-mainnet.g.alchemy.com:443) |
| AllProviders | not-applicable | no | timeout | Unknown Error Occured In OASISBootLoader In Method RegisterProviderInternal. Reason: System.ArgumentException: Neo4j requires an explicit connection s |
| CargoOASIS | not-applicable | no | 0 | Error: Name or service not known (api2.cargo.build:443) |
| ChainLinkOASIS | not-applicable | yes | 0 | Press any key to exit... |
| ENSOASIS | not-applicable | no | 0 | FAIL  activate: ENSOASIS activation failed: Network is unreachable (ethereum-rpc.publicnode.com:443) |
| GitcoinPassportOASIS | not-applicable | no | 0 | FAIL  activate: Name or service not known (api.scorer.gitcoin.co:443) |
| GOMapOASIS | not-applicable | no | 0 | Done. |
| InfuraOASIS | not-applicable | no | 0 | FAIL  activate: Connection refused (mainnet.infura.io:443) |
| LayerZeroOASIS | not-applicable | no | 0 | FAIL  activate: Connection refused (scan.layerzero-api.com:443) |
| LitProtocolOASIS | not-applicable | yes | 0 | FAIL  save avatar: LitProtocolOASIS: Avatar creation is wallet-driven — save not supported. |
| LivepeerOASIS | not-applicable | no | 0 | FAIL  activate: Network is unreachable (livepeer.studio:443) |
| MapboxOASIS | not-applicable | no | 1 | Enable OASIS_ROUTING_LIVE_TESTS and configure OASIS_MAPBOX_ACCESS_TOKEN. |
| MoralisOASIS | not-applicable | no | 0 | FAIL  activate: Moralis API activation failed. |
| NextGenSoftware.OASIS.API.Core.Apollo.Server | not-applicable | no | 0 | Server Shutdown. |
| NextGenSoftware.OASIS.API.Core.ARC.Membrane | not-applicable | no | 0 | RenderText: True |
| OrionProtocolOASIS | not-applicable | no | 0 | Error: Error activating OrionProtocolOASIS: Network is unreachable (trade.orionprotocol.io:443) |
| PrivyOASIS | not-applicable | no | 0 | FAIL  activate: Network is unreachable (auth.privy.io:443) |
| PushProtocolOASIS | not-applicable | no | 0 | FAIL  activate: Connection refused (backend.epns.io:443) |
| SafeOASIS | not-applicable | no | 0 | FAIL  activate: Connection refused (api.safe.global:443) |
| SuiZkLoginOASIS | not-applicable | no | 0 | FAIL  activate: Connection refused (fullnode.mainnet.sui.io:443) |
| TheGraphOASIS | not-applicable | no | 0 | FAIL  activate: TheGraphOASIS: THEGRAPH_SUBGRAPH_URL must be set. |
| WakuOASIS | not-applicable | no | 0 | FAIL  activate: Connection refused (localhost:8645) |
| WorldIDOASIS | not-applicable | no | 0 | FAIL  activate: WorldIDOASIS: WORLDID_APP_ID must be set. |
| WRLD3DOASIS | not-applicable | no | 0 | Press any key to exit... |
| ZkSyncSSOOASIS | not-applicable | no | 0 | FAIL  activate: Connection refused (mainnet.era.zksync.io:443) |

- Run 46962824323: Convex passes on a self-hosted backend (`convex-backend` pinned to its verified digest) and ThreeFold against MinIO as its QSS S3 gateway; 121 full passes. Holo saved and loaded against a local Holochain 0.7.1 conductor but was counted needs-backend because HoloNET first tried to download its own conductor; the harness now connects without starting one.

## Providers with no harness project (2026-12-04)

The master list has 240 provider projects (`Docs/MASTER_ROADMAP.md`). On 2026-12-04, 72 of them had no TestHarness project.
Each now has a harness or a reason. Signed: Tess (Claude).

New harness projects (15), each running a real save, load and compare round trip against a local backend:

| Provider | Local backend in CI |
|---|---|
| AWSS3OASIS | MinIO bucket `awss3` |
| TigrisOASIS | MinIO bucket `tigris` (S3 API) |
| FlyIOOASIS | Postgres database `oasis_flyio` |
| NileOASIS | Postgres database `oasis_nile` |
| VercelKVOASIS | Redis behind serverless-redis-http 0.0.10 (Upstash REST), its own instance |
| NATSJetStreamOASIS | nats 2.10.24 with JetStream |
| DaprOASIS | daprd 1.14.4 sidecar with a Redis state store component |
| DenoDeployOASIS | self-hosted denokv 0.14.0 (KV Connect) |
| FhenixOASIS, RoninOASIS, ImmutableZkEVMOASIS | the OASIS storage contract on the local Anvil chain |
| SignProtocolOASIS | local Hardhat chain with the Sign Protocol SP contract (chain job `signprotocol`) |
| FastlyOASIS | OASIS KV Compute service on Viceroy 0.22.0 (chain job `fastly`) |
| FlowOASIS | Flow emulator (CLI v2.19.0) with the OasisKv contract (chain job `flow`) |
| NetlifyBlobsOASIS, OracleObjectStorageOASIS | none yet: hosted only, see below |

No harness, with the reason:

- Non-storage providers (51), per `PROVIDER_MATRIX.md`: they store no records, so there is no round trip to run; the runner
  already excludes non-storage harnesses. AnkrOASIS, AxelarOASIS, BiconomyOASIS, BittensorOASIS, BlockscoutOASIS, ChainflipOASIS, ChainlinkFunctionsOASIS, CivicOASIS, ConnextOASIS, CovalentOASIS, DecentralandOASIS, DuneAnalyticsOASIS, ENSOffchainOASIS, EigenLayerOASIS, EspressoSystemsOASIS, GaladrielOASIS, GelatoNetworkOASIS, GoldskyOASIS, GoogleMapsOASIS, HEREMapsOASIS, HolonymOASIS, HyperlaneOASIS, IntelOpenVINOOASIS, LayerZeroV2OASIS, MapLibreOASIS, MoralisStreamsOASIS, NansenOASIS, NianticLightshipOASIS, OpenZeppelinDefenderOASIS, PimlicoOASIS, PolygonIDOASIS, PrivyServerWalletsOASIS, ProofOfHumanityOASIS, QuickNodeOASIS, ReadyPlayerMeOASIS, ReclaimProtocolOASIS, ReservoirOASIS, RitualOASIS, SelfProtocolOASIS, StargateOASIS, SubqueryOASIS, SynapseOASIS, TemporalOASIS, TenderlyOASIS, TheSandboxOASIS, WormholeOASIS, XMTPOASIS, ZapperOASIS, ZeroDevOASIS, deBridgeOASIS, zkPassOASIS.
- EASOASIS: read-only attestation reader. `SaveHolonAsync` returns `NoRecordStore` (`EASOASIS.cs`), so no round trip exists.
- EdgeSQLiteOASIS and HoloOASIS.Edge: Edge Runtime sync journal and replication target, not `IOASISStorageProvider`
  implementations; they are covered by the Edge Runtime tests.
- HoloOASIS.Desktop: obsolete legacy variant of HoloOASIS. HoloOASIS.Unity: a wrapper around the canonical HoloOASIS client,
  whose own harness runs against a local Holochain 0.7.1 conductor.
- NetlifyBlobsOASIS and OracleObjectStorageOASIS: hosted services only (the local Netlify Blobs runtime does not serve the
  API path this provider uses). They need accounts: ACTIONS-FOR-DAVID `HARNESS-PROVIDER-ACCOUNTS-2026-12-01`.

## PLANOASIS: no harness yet (2026-12-06, Tess (Claude))

PLANOASIS stays outside the applicable total for now. David confirmed PLAN is fine as it is, so no gRPC rewrite is planned:

- The provider calls `https://api.plan-systems.org/v1` and `https://api.plan.network/avatars/{id}`. On 2026-12-04 the first did not resolve in DNS and the second did not respond, so a harness has nothing to reach.
- Its row reads no-round-trip. It becomes applicable when a reachable PLAN backend exists.

## Resume point (2026-12-06, Tess (Claude))

- Run 47619915290 on work/harness-run 00b9462c: 133/154 applicable pass. Not passing: CardanoOASIS (devnet did not index the funding; the harness now prints the last utxo response), AWSS3OASIS (fixed: the harness client now sets MaxErrorRetry = 0), MoralisDBOASIS, BigQueryOASIS (account or emulator limits), SnowflakeOASIS (timeout), and the needs-backend and needs-config rows listed in ACTIONS-FOR-DAVID HARNESS-PROVIDER-ACCOUNTS-2026-12-01.
- Next: rerun on work/harness-run after the Cardano and AWSS3 fixes; read the harness-results artifact; update these counts and MASTER_ROADMAP track 7.

## Earlier resume point (paused 2026-12-02 at the weekly usage limit)

- Landed: 119/145 applicable full passes (run 46946249969, work/harness-run aaadfe37), on Development and master.
- In flight, not landed: run 46962824323 on work/harness-run c6a2f246 (Convex backend `latest` matching the 1.48 CLI,
  Holo against a local Holochain 0.7.1 conductor, ThreeFold against MinIO as its QSS S3 gateway). On resume: read
  that run's `harness-results` artifact, fix what it shows, and land it with the scratch `land.py` procedure
  (merge the verified work/harness-run commit into Development, update this ledger, ACTIONS-FOR-DAVID and
  MASTER_ROADMAP track 7 on Development and master).
- Pushes to work/harness-run stopped starting runs on 2026-12-02; dispatch with
  `gh workflow run provider-testharness-run.yml --ref work/harness-run`.
- Holo: the `hc sandbox` flags in Scripts/CI/chains/holo.sh are untested; check the job log first.
- Convex: the backend image is `ghcr.io/convex/convex-backend:latest` (logged digest in the job); pin it to that
  digest once a run passes.
- Remaining after these: rows needing accounts or hosted services (ACTIONS-FOR-DAVID
  HARNESS-PROVIDER-ACCOUNTS-2026-12-01), BigQuery (emulator rejects the provider MERGE; needs an account).

## Component test projects not written, and why (2026-12-07, Tess (Claude))

The per-component totals are in `Docs/WIP/Testing/TEST_COVERAGE_INVENTORY.md`. These are the gaps that remain.

| Component | Missing | Reason |
|---|---|---|
| Spectre.Console.ImageSharp, Spectre.Console.Testing | all | Vendored; excluded from the solution because they need C# 7.3 (`Scripts/solution-coverage-ignore.txt`). |
| IpfsHttpClient | all | Its 22 vendored tests (`IpfsHttpClientTests`) need a running IPFS daemon and no workflow starts one, so they are not counted. |
| Documentation (net-ipfs-http-client doc) | all | Documentation build project with no code. |
| EOSNewYork.EOSCore | all | Vendored, compiled into EOSIOOASIS; its own csproj does not build. |
| OGEditorSDK.Native | all | NativeAOT export layer; publishing it needs the native C++ build tools, which are only on CI runners. |
| HoloOASIS.Edge | harness | Needs a real Holochain conductor with the OASIS hApp installed. |
| ARC.Membrane | integration | Every PsyberManager method throws NotSupportedException (no ARC HUD renderer), so there is nothing to integrate with. |
| STAR OAPP DNA templates (Console.DLL, Console.NuGet) | all | Source templates with placeholders; they are generated from, not run. |
| Edge.NearbySync.Ble | all | Needs the Android and iOS workloads (owner: Warp). |
| Edge.Unity (NuGet) | all | Packaging project with no source of its own (owner: Warp). |
| Native endpoints, Contracts, Edge Messaging/NearbySync/Runtime, ONODE Client/Manager/Service, Scripts, Tools, WEB6 to WEB10, MCP | as listed in the inventory | Owner: Warp. WEB6 items are on PR 558 and count once it lands. |
| HoloNET-ORM | all (here) | Its tests live with HoloNET in `holochain-client-csharp` (`HoloNET.Client.Tests`: fake-conductor and live ORM tests; plus its TestHarness), which builds that repo's own copy of the ORM, so they do not test this submodule's files. Writing a second set here would duplicate them. |

Weak or gated coverage that the counts do not show:

- `STAR` core harness and integration test cover first-run DNA creation, template validation and the refusal to boot with a
  damaged OASIS DNA. A successful ignition needs a storage provider and creates the whole Omniverse; it is not covered.
- `API.Managers` harness covers MapManager with no provider only: nothing implements the Contracts `IOASISMapProvider` it takes.
- `OGEngine.Client.Tests` has two opt-in tests that report as skipped unless their gate runs them: the live three-game sync
  (`Scripts/run_live_three_game_sync_test.ps1`) and the native DLL check (`OGENGINE_NATIVE_TEST_DLL`).
