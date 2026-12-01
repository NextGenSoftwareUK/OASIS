# Provider TestHarness run ledger

## Counts (2026-12-01, run 46582120752)

- **Full pass: 40/172.** At least one save and one load each reported success, exit code 0, no failure text.
- **Activates: 43/172.** Activation reported success, whether or not anything was then stored.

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

## Open work, in order

1. `no-round-trip` (3): ChainLinkOASIS and PLANOASIS report activation only, WRLD3DOASIS is a map service; none
   exposes a record store through its harness.
2. `no-proof` (9): Avalanche, Base, COSMOS and Web3Core need a chain devnet; SOLID needs a pod server; the legacy
   Neo4jOASIS harness is commented out (Neo4jOASIS2 covers the current provider); GOMap, ARC Membrane and the Apollo
   server are not storage providers.
3. `errors-reported` (7): ArbitrumOASIS, EthereumOASIS and SOLANAOASIS need a chain devnet; Moralis needs a key;
   MongoOASIS rejects the harness key `testkey` with a format exception; PinotOASIS gets 403 from its server.
4. Remaining local backends (Matrix room, GUN relay, XRPL and Zcash nodes, chain devnets).
5. Rows that need accounts or keys: `PROVIDER-API-KEYS-2026-11-30` in ACTIONS-FOR-DAVID.

## Summary

| Status | Count | Meaning |
|---|---|---|
| pass | 40 | Full pass |
| no-round-trip | 3 | Reported success, but not both a save and a load |
| no-proof | 9 | Exit 0 and no failure text, but nothing shows an operation succeeded |
| errors-reported | 7 | Ran, but reported an error |
| crash | 4 | Non-zero exit or unhandled exception |
| needs-config | 50 | Stops for missing configuration or credentials |
| needs-backend | 58 | Cannot reach a server: a public service (blocked on purpose) or a backend not started |
| timeout | 1 | Did not finish in 45 s |

## Harnesses

| Harness | Status | Activates | Exit | First error or last output line |
|---|---|---|---|---|
| ArangoDBOASIS | pass | yes | 0 |  |
| ArcadeDBOASIS | pass | yes | 0 |  |
| AzureStorageOASIS | pass | yes | 0 |  |
| CassandraOASIS | pass | yes | 0 |  |
| ChromaOASIS | pass | yes | 0 |  |
| ClickHouseOASIS | pass | yes | 0 |  |
| CockroachDBOASIS | pass | yes | 0 |  |
| CouchbaseOASIS | pass | yes | 0 |  |
| CouchDBOASIS | pass | yes | 0 |  |
| DragonflyOASIS | pass | yes | 0 |  |
| DuckDBOASIS | pass | yes | 0 |  |
| ElasticsearchOASIS | pass | yes | 0 |  |
| GarnetOASIS | pass | yes | 0 |  |
| InfluxDBOASIS | pass | yes | 0 |  |
| IPFSOASIS | pass | yes | 0 |  |
| KeyDBOASIS | pass | yes | 0 |  |
| LitestreamOASIS | pass | yes | 0 |  |
| LocalFileOASIS | pass | yes | 0 |  |
| MeilisearchOASIS | pass | yes | 0 |  |
| MemcachedOASIS | pass | yes | 0 |  |
| MinIOOASIS | pass | yes | 0 |  |
| MongoDBOASIS | pass | yes | 0 |  |
| Neo4jOASIS2 | pass | yes | 0 |  |
| OpenSearchOASIS | pass | yes | 0 |  |
| PgVectorOASIS | pass | yes | 0 |  |
| PlanetScaleOASIS | pass | yes | 0 |  |
| PostgreSQLOASIS | pass | yes | 0 |  |
| PouchDBOASIS | pass | yes | 0 |  |
| QdrantOASIS | pass | yes | 0 |  |
| RavenDBOASIS | pass | yes | 0 |  |
| RedisOASIS | pass | yes | 0 |  |
| ScyllaDBOASIS | pass | yes | 0 |  |
| SolrOASIS | pass | yes | 0 |  |
| SQLLiteDBOASIS | pass | yes | 0 |  |
| SQLServerDBOASIS | pass | yes | 0 |  |
| SurrealDBOASIS | pass | yes | 0 |  |
| TimescaleDBOASIS | pass | yes | 0 |  |
| TypesenseOASIS | pass | yes | 0 |  |
| ValKeyOASIS | pass | yes | 0 |  |
| WeaviateOASIS | pass | yes | 0 |  |
| ChainLinkOASIS | no-round-trip | yes | 0 | Press any key to exit... |
| PLANOASIS | no-round-trip | yes | 0 | Press any key to exit... |
| WRLD3DOASIS | no-round-trip | no | 0 | Press any key to exit... |
| AvalancheOASIS | no-proof | no | 0 | ✨ Test completed! Press any key to exit... |
| BaseOASIS | no-proof | no | 0 | ✨ Test completed! Press any key to exit... |
| COSMOSOASIS | no-proof | no | 0 | NEXTGEN SOFTWARE IPFSOASIS TEST HARNESS V1.1 |
| GOMapOASIS | no-proof | no | 0 | Done. |
| Neo4jOASIS | no-proof | no | 0 | NEXTGEN SOFTWARE Neo4jOASIS TEST HARNESS - Entry point (harness code commented out). |
| NextGenSoftware.OASIS.API.Core.Apollo.Server | no-proof | no | 0 | Server Shutdown. |
| NextGenSoftware.OASIS.API.Core.ARC.Membrane | no-proof | no | 0 | RenderText: True |
| SOLIDOASIS | no-proof | no | 0 | Press any key to exit... |
| Web3CoreOASIS | no-proof | no | 0 | (no output) |
| ArbitrumOASIS | errors-reported | no | 0 | Is NFT Minted: False, Error in MintNFTAsync method in ArbitrumOASIS while minting nft. Reason: ArbitrumOASIS is not activated; ActivateProvider must s |
| EthereumOASIS | errors-reported | no | 0 | Transaction performing failed! Reason: Error in SendTransactionAsync method in EthereumOASIS sending transaction. Reason: EthereumOASIS is not activat |
| MongoOASIS | errors-reported | no | 0 | ❌ Error: Error in GetAvatarAsync method in AvatarRepository loading Avatar. Reason: System.FormatException: 'testkey' is not a valid 24 digit hex stri |
| MoralisDBOASIS | errors-reported | no | 0 | Error: Moralis API activation failed. |
| MoralisOASIS | errors-reported | no | 0 | FAIL  activate: Moralis API activation failed. |
| PinotOASIS | errors-reported | no | 0 | FAIL: PinotOASIS could not reach its store: Response status code does not indicate success: 403 (Forbidden). |
| SOLANAOASIS | errors-reported | no | 0 | [05:35:43] MintNFTAsync Error: SolanaOASIS is not activated; ActivateProvider must succeed before minting. |
| BlueSkyOASIS | crash | no | 1 | usage: save <guid> <name> \| load <guid> \| delete <guid> \| post <text> |
| CelestiaOASIS | crash | no | 2 | Set OASIS_CELESTIA_URL and OASIS_CELESTIA_TOKEN (see fixture/start-celestia.sh) and try again. |
| MapboxOASIS | crash | no | 1 | Enable OASIS_ROUTING_LIVE_TESTS and configure OASIS_MAPBOX_ACCESS_TOKEN. |
| TONOASIS | crash | no | -6 | Unhandled exception. System.InvalidOperationException: Explicit native configuration required: TONOASIS_NODE_EXECUTABLE |
| AbstractOASIS | needs-config | no | 0 | FAIL  activate: Error activating AbstractOASIS through Web3CoreOASIS. Reason: The EVM provider requires an RPC URI, private key and deployed contract  |
| AllProviders | needs-config | no | timeout | Unknown Error Occured In OASISBootLoader In Method RegisterProviderInternal. Reason: System.ArgumentException: Neo4j requires an explicit connection s |
| ArweaveOASIS | needs-config | no | 0 | FAIL  activate: Error occurred in ArweaveOASIS Provider in ActivateProviderAsync. Reason: ArweaveOASIS is a writable storage provider and requires a J |
| AWSOASIS | needs-config | no | -6 | Unhandled exception. System.ArgumentException: Explicit credentials require an access key and secret key. |
| AztecOASIS | needs-config | no | 0 | FAIL  activate: AztecOASIS could not reach its store: Aztec storage requires an explicit OasisKv contract, storage account, Kubo endpoint and record e |
| BasechainOASIS | needs-config | no | 0 | FAIL  activate: Error activating BasechainOASIS through Web3CoreOASIS. Reason: The EVM provider requires an RPC URI, private key and deployed contract |
| BerachainOASIS | needs-config | no | 0 | FAIL  activate: Error activating BerachainOASIS through Web3CoreOASIS. Reason: The EVM provider requires an RPC URI, private key and deployed contract |
| BigQueryOASIS | needs-config | no | 0 | FAIL: BigQueryOASIS: ActivateProviderAsync failed: Your default credentials were not found. To set up Application Default Credentials, see https://clo |
| BlockStackOASIS | needs-config | no | 0 | Activate -> Success: False, Message: BlockStackOASIS could not reach its store: BlockStack storage requires an explicit Gaia hub URL, bucket key and r |
| BNBChainOASIS | needs-config | no | 0 | ❌ Provider activation failed: Error activating BNBChainOASIS through Web3CoreOASIS. Reason: The EVM provider requires an RPC URI, private key and depl |
| CardanoOASIS | needs-config | no | 0 | Error: CardanoOASIS could not reach its store: Cardano storage requires an explicit Blockfrost-compatible API, signing key, Kubo endpoint and record e |
| CeramicOASIS | needs-config | no | -6 | Unhandled exception. System.InvalidOperationException: CERAMICOASIS_SERVICE_URL is required. |
| ConvexOASIS | needs-config | no | -6 | Unhandled exception. System.InvalidOperationException: Set CONVEXOASIS_DEPLOYMENTURL and CONVEXOASIS_DEPLOYKEY for the disposable Convex test deployme |
| ElrondOASIS | needs-config | no | 0 | ❌ Failed to activate Elrond provider: ElrondOASIS could not reach its store: MultiversX storage requires an explicit proxy, chain id, funded storage a |
| FantomOASIS | needs-config | no | 0 | ❌ Provider activation failed: Error activating FantomOASIS through Web3CoreOASIS. Reason: The EVM provider requires an RPC URI, private key and deploy |
| FilecoinOASIS | needs-config | no | 0 |  |
| FirebaseOASIS | needs-config | no | 0 | FAIL  activate: FirebaseOASIS: Error activating provider — An invalid request URI was provided. Either the request URI must be an absolute URI or Base |
| GoogleCloudOASIS | needs-config | no | 0 | FAIL  activate: Error activating Google Cloud provider: Your default credentials were not found. To set up Application Default Credentials, see https: |
| HashgraphOASIS | needs-config | no | 0 | Error: HashgraphOASIS could not reach its store: Hedera storage requires an explicit contract, operator, signing key, encryption key and fee configura |
| LineaOASIS | needs-config | no | 0 | Error: Error activating LineaOASIS through Web3CoreOASIS. Reason: The EVM provider requires an RPC URI, private key and deployed contract address. |
| MatrixOASIS | needs-config | no | -6 | Unhandled exception. System.InvalidOperationException: Could not construct MatrixOASIS - A Matrix room ID (!opaque:server) is required. (Parameter 'ro |
| MidenOASIS | needs-config | no | 0 | FAIL  activate: MidenOASIS could not reach its store: Miden storage requires an explicit node RPC endpoint, storage account, Kubo endpoint and record  |
| MonadOASIS | needs-config | no | 0 | FAIL  activate: Error activating MonadOASIS through Web3CoreOASIS. Reason: The EVM provider requires an RPC URI, private key and deployed contract add |
| Neo4jOASIS.Aura | needs-config | no | -6 | Unhandled exception. System.InvalidOperationException: Set OASIS_AURA_URI to your Aura bolt URI. |
| NeonOASIS | needs-config | no | -6 | Unhandled exception. System.InvalidOperationException: Set NEONOASIS_CONNECTIONSTRING to the disposable Neon test database. |
| NostrOASIS | needs-config | no | 0 | FAIL  activate: NostrOASIS could not reach its store: Nostr storage requires explicit relays, a secret key and a record encryption key. |
| ONION-Protocol | needs-config | no | -6 | Unhandled exception. System.InvalidOperationException: ONION_SERVICE_URL is required. |
| OptimismOASIS | needs-config | no | 0 | Error: Error activating OptimismOASIS through Web3CoreOASIS. Reason: The EVM provider requires an RPC URI, private key and deployed contract address. |
| OracleDBOASIS | needs-config | no | 0 | FAIL  activate: OracleDBOASIS: Error activating provider — ORA-50007: Connection string is not well-formed |
| PocketBaseOASIS | needs-config | no | 0 | FAIL  activate: PocketBaseOASIS: Error activating provider — An invalid request URI was provided. Either the request URI must be an absolute URI or Ba |
| PolygonOASIS | needs-config | no | 0 | Error: Error activating PolygonOASIS through Web3CoreOASIS. Reason: The EVM provider requires an RPC URI, private key and deployed contract address. |
| RadixOASIS | needs-config | no | 0 |  |
| RootstockOASIS | needs-config | no | 0 | Error: Error activating RootstockOASIS through Web3CoreOASIS. Reason: The EVM provider requires an RPC URI, private key and deployed contract address. |
| ScrollOASIS | needs-config | no | 0 | Error: Error activating ScrollOASIS through Web3CoreOASIS. Reason: The EVM provider requires an RPC URI, private key and deployed contract address. |
| ScuttlebuttOASIS | needs-config | no | 0 | ❌ Error in Scuttlebutt Provider Test Harness: Set OASIS_SSB_STORAGE_TOKEN. |
| SeiOASIS | needs-config | no | 0 | FAIL  activate: Error activating SeiOASIS through Web3CoreOASIS. Reason: The EVM provider requires an RPC URI, private key and deployed contract addre |
| StarknetOASIS | needs-config | no | 0 | FAIL  activate: StarknetOASIS could not reach its store: Starknet storage requires an explicit RPC, OasisKv contract, deployed storage account key, Ku |
| StellarOASIS | needs-config | no | 0 | FAIL  activate: StellarOASIS could not reach its store: Stellar storage requires an explicit Horizon endpoint, network passphrase, Ed25519 storage key |
| SupabaseOASIS | needs-config | no | -6 | Unhandled exception. System.InvalidOperationException: Set SUPABASEOASIS_SUPABASEURL and SUPABASEOASIS_APIKEY for the disposable Supabase test project |
| TablelandOASIS | needs-config | no | -6 | Unhandled exception. System.InvalidOperationException: TABLELAND_RPC_URL is required. |
| TelegramOASIS | needs-config | no | 0 | ❌ Test harness error: TELEGRAM_BOT_TOKEN is required. |
| TheGraphOASIS | needs-config | no | 0 | FAIL  activate: TheGraphOASIS: THEGRAPH_SUBGRAPH_URL must be set. |
| ThreeFoldOASIS | needs-config | no | 0 | ❌ Error in ThreeFold Provider Test Harness: ThreeFold QSS connection string is required. (Parameter 'connectionString') |
| TRONOASIS | needs-config | no | 0 | Activation: Error activating TRON provider: TRON requires explicit full node and solidity node gRPC endpoints and a genesis block ID. |
| TursoOASIS | needs-config | no | 0 | FAIL  activate: TursoOASIS: Error activating provider — An invalid request URI was provided. Either the request URI must be an absolute URI or BaseAdd |
| UrbitOASIS | needs-config | no | 0 | FAIL  activate: UrbitOASIS could not reach its store: UrbitOASIS needs the ship's +code to log in to Eyre. |
| WorldIDOASIS | needs-config | no | 0 | FAIL  activate: WorldIDOASIS: WORLDID_APP_ID must be set. |
| XRPLOASIS | needs-config | no | 0 | Error: XRPLOASIS could not reach its store: XRPL storage requires an explicit RPC endpoint, Ed25519 storage key, Kubo endpoint and record encryption k |
| ZcashOASIS | needs-config | no | 0 | FAIL  activate: ZcashOASIS could not reach its store: Zcash storage requires an explicit storage address, Kubo endpoint and record encryption key. |
| ZkSyncOASIS | needs-config | no | 0 | Error: Error activating zkSyncOASIS through Web3CoreOASIS. Reason: The EVM provider requires an RPC URI, private key and deployed contract address. |
| ActivityPubOASIS | needs-backend | no | 0 | ❌ Activation failed: Error activating ActivityPub provider: Network is unreachable (mastodon.social:443) |
| AkashOASIS | needs-backend | no | 0 | FAIL  activate: Name or service not known (api.akash.network:443) |
| AlchemyOASIS | needs-backend | no | 0 | FAIL  activate: Connection refused (eth-mainnet.g.alchemy.com:443) |
| AlgoliaOASIS | needs-backend | no | 0 | FAIL: AlgoliaOASIS: Error activating — Name or service not known (appid-dsn.algolia.net:443) |
| AlgorandOASIS | needs-backend | no | 0 | FAIL  activate: AlgorandOASIS: Error activating: Network is unreachable (mainnet-api.algonode.cloud:443) |
| AppwriteOASIS | needs-backend | no | 0 | FAIL  activate: AppwriteOASIS could not reach its store: Connection refused (127.0.0.1:1) |
| AptosOASIS | needs-backend | no | 0 | Error: Error activating Aptos provider: Error making request to https://api.mainnet.aptoslabs.com/v1 |
| AzureCosmosDBOASIS | needs-backend | no | -6 | Error Loading Avatar By Email! Reason: Error in EnsureDbSetupAsync in AzureCosmosDBOASIS Provider. Reason: System.Net.Http.HttpRequestException: Conne |
| BitcoinOASIS | needs-backend | no | 0 | Error: Error activating Bitcoin provider: Network is unreachable (blockstream.info:443) |
| CargoOASIS | needs-backend | no | 0 | Error: Name or service not known (api2.cargo.build:443) |
| CloudflareD1OASIS | needs-backend | no | 0 | FAIL  activate: CloudflareD1OASIS could not reach its store: Network is unreachable (api.cloudflare.com:443) |
| CloudflareOASIS | needs-backend | no | 0 | FAIL  activate: CloudflareOASIS could not reach its store: Network is unreachable (api.cloudflare.com:443) |
| CloudinaryOASIS | needs-backend | no | 0 | FAIL: CloudinaryOASIS: Error activating — Connection refused (api.cloudinary.com:443) |
| CosmosBlockChainOASIS | needs-backend | no | 0 | Error: CosmosBlockChainOASIS could not reach its store: Cosmos storage requires its owner signing key. |
| DatabricksOASIS | needs-backend | no | 0 | FAIL: DatabricksOASIS: ActivateProviderAsync failed: Name or service not known (dbc-abc.cloud.databricks.com:443) |
| DiscordOASIS | needs-backend | no | 0 | FAIL  activate: Connection refused (discord.com:443) |
| DruidOASIS | needs-backend | no | 0 | FAIL: DruidOASIS could not reach its store: Connection refused (localhost:8888) |
| DynamoDBOASIS | needs-backend | no | 0 | Activation Result: Failed - DynamoDBOASIS: Connection refused (dynamodb.us-east-1.amazonaws.com:443) |
| EclipseOASIS | needs-backend | no | 0 | FAIL  activate: Unknown Error Occured In SolanaOASIS Provider in ActivateProviderAsync. Reason: System.InvalidOperationException: Solana RPC health ch |
| ENSOASIS | needs-backend | no | 0 | FAIL  activate: ENSOASIS activation failed: Network is unreachable (ethereum-rpc.publicnode.com:443) |
| EOSIOOASIS | needs-backend | no | -6 | Run_SendTransactionAsync-->SendTransactionAsync()-->Failed... |
| FarcasterOASIS | needs-backend | no | 0 | FAIL  activate: FarcasterOASIS: Error activating provider: Connection refused (api.neynar.com:443) |
| FaunaOASIS | needs-backend | no | 0 | FAIL  activate: FaunaOASIS: Error activating — Name or service not known (db.fauna.com:443) |
| GitcoinPassportOASIS | needs-backend | no | 0 | FAIL  activate: Name or service not known (api.scorer.gitcoin.co:443) |
| GUNOASIS | needs-backend | no | 0 | FAIL  activate: GUNOASIS could not reach its store: Unable to connect to the remote server |
| HoloOASIS | needs-backend | no | 0 | Error in HoloNETClient.StartConductor method.. Error Details: System.Net.Http.HttpRequestException: Connection refused (github.com:443) |
| InfuraOASIS | needs-backend | no | 0 | FAIL  activate: Connection refused (mainnet.infura.io:443) |
| LanceDBOASIS | needs-backend | no | 0 | FAIL: LanceDBOASIS could not reach its store: Name or service not known (db.lancedb.com:443) |
| LayerZeroOASIS | needs-backend | no | 0 | FAIL  activate: Connection refused (scan.layerzero-api.com:443) |
| LensOASIS | needs-backend | no | 0 | FAIL  activate: LensOASIS: Error activating provider: Network is unreachable (api.lens.xyz:443) |
| LensV2OASIS | needs-backend | no | 0 | FAIL  activate: Name or service not known (api-v2.lens.dev:443) |
| LitProtocolOASIS | needs-backend | yes | 0 | FAIL  save avatar: LitProtocolOASIS: Avatar creation is wallet-driven — save not supported. |
| LivepeerOASIS | needs-backend | no | 0 | FAIL  activate: Network is unreachable (livepeer.studio:443) |
| LoomOASIS | needs-backend | no | 0 | FAIL  activate: LoomOASIS: Error activating provider: Name or service not known (api.loom.com:443) |
| MarqoOASIS | needs-backend | no | 0 | FAIL: MarqoOASIS could not reach its store: Connection refused (localhost:8882) |
| MilvusOASIS | needs-backend | no | 0 | FAIL: MilvusOASIS: ActivateProviderAsync failed: Connection refused (localhost:19530) |
| MotherDuckOASIS | needs-backend | no | 0 | FAIL: DuckDBOASIS: ActivateProviderAsync failed: DuckDBOpen failed: IO Error: Failed to download extension "motherduck" at URL "http://extensions.duck |
| NEAROASIS | needs-backend | no | 0 | Error: Error activating NEAR provider: NEAR SDK operation failed: fetch failed |
| OrbitDBOASIS | needs-backend | no | 0 | FAIL  activate: OrbitDBOASIS could not reach its store: Connection refused (localhost:3999) |
| OrionProtocolOASIS | needs-backend | no | 0 | Error: Error activating OrionProtocolOASIS: Network is unreachable (trade.orionprotocol.io:443) |
| PineconeOASIS | needs-backend | no | 0 | FAIL: PineconeOASIS could not reach its store: Connection refused (oasis-storage-abc123.svc.us-east-1-aws.pinecone.io:443) |
| PolkadotOASIS | needs-backend | no | 0 | Error: Error activating Polkadot provider: Network is unreachable (rpc.polkadot.io:443) |
| PolybaseOASIS | needs-backend | no | 0 | FAIL  activate: Connection refused (testnet.polybase.xyz:443) |
| PrivyOASIS | needs-backend | no | 0 | FAIL  activate: Network is unreachable (auth.privy.io:443) |
| PushProtocolOASIS | needs-backend | no | 0 | FAIL  activate: Connection refused (backend.epns.io:443) |
| QuestDBOASIS | needs-backend | no | 0 | FAIL: QuestDBOASIS: Error activating — Failed to connect to 127.0.0.1:8812 |
| RedshiftOASIS | needs-backend | no | 0 | FAIL: RedshiftOASIS: ActivateProviderAsync failed: Failed to connect to 127.0.0.1:5439 |
| SafeOASIS | needs-backend | no | 0 | FAIL  activate: Connection refused (api.safe.global:443) |
| SEEDSOASIS | needs-backend | no | 0 | ❌ Failed to activate SEEDS provider: SEEDSOASIS could not activate its Telos storage transport. Error occured in ActivateProviderAsync method in EOSIO |
| StoryProtocolOASIS | needs-backend | no | 0 | FAIL  activate: Name or service not known (api.storyprotocol.xyz:443) |
| SuiOASIS | needs-backend | no | 0 | Error: SuiOASIS could not reach its store: fetch failed |
| SuiZkLoginOASIS | needs-backend | no | 0 | FAIL  activate: Connection refused (fullnode.mainnet.sui.io:443) |
| TelosOASIS | needs-backend | no | 0 | ✅ Provider Activated: Failed |
| UpstashOASIS | needs-backend | no | 0 | Activation Result: Failed - UpstashOASIS: Connection refused (test.upstash.io:443) |
| WakuOASIS | needs-backend | no | 0 | FAIL  activate: Connection refused (localhost:8645) |
| XataOASIS | needs-backend | no | 0 | FAIL: XataOASIS: ActivateProviderAsync failed: Name or service not known (workspace.region.xata.sh:443) |
| ZillizOASIS | needs-backend | no | 0 | FAIL: ZillizOASIS: ActivateProviderAsync failed: Name or service not known (in01-abc.aws-us-west-2.vectordb.zillizcloud.com:443) |
| ZkSyncSSOOASIS | needs-backend | no | 0 | FAIL  activate: Connection refused (mainnet.era.zksync.io:443) |
| SnowflakeOASIS | timeout | no | timeout | --- Provider Activation --- |
