# Provider TestHarness run ledger

Runs passing: **50/172** (2026-11-30, run 46532149098).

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
- Harness input faults (not provider bugs, left as they are): SQLite harness saves a new holon with a local-time
  DeletedDate, which the provider rejects by design.

## Open work, in order

1. Provider faults: Couchbase activation does not wait for the cluster to be ready; NEAR bridge cannot load its Node packages in CI.
2. Harness factories cannot pass `byte[]` or `string[]` constructor values (AzureStorage, GUN, OrbitDB, Matrix, RavenDB).
3. Remaining local backends (Couchbase, Redis family with its encryption key setting, chain devnets).
4. Rows that need accounts or keys: `PROVIDER-API-KEYS-2026-11-30` in ACTIONS-FOR-DAVID.

## Summary

| Status | Count | Meaning |
|---|---|---|
| pass | 50 | Exit 0 with no error text (a heuristic; only rows with a local backend or a local file store prove real operations) |
| errors-reported | 13 | Ran, but reported an error |
| crash | 10 | Non-zero exit or unhandled exception |
| needs-config | 52 | Stops for missing configuration or credentials |
| needs-backend | 46 | Cannot reach a server: a public service (blocked on purpose) or a backend not started yet |
| timeout | 1 | Did not finish in 45 s |

## Harnesses

| Harness | Status | Exit | First error line |
|---|---|---|---|
| AkashOASIS | pass | 0 |  |
| ArangoDBOASIS | pass | 0 |  |
| ArcadeDBOASIS | pass | 0 |  |
| AvalancheOASIS | pass | 0 |  |
| BaseOASIS | pass | 0 |  |
| CassandraOASIS | pass | 0 |  |
| ChainLinkOASIS | pass | 0 |  |
| ChromaOASIS | pass | 0 |  |
| ClickHouseOASIS | pass | 0 |  |
| CockroachDBOASIS | pass | 0 |  |
| COSMOSOASIS | pass | 0 |  |
| CouchDBOASIS | pass | 0 |  |
| DuckDBOASIS | pass | 0 |  |
| ElasticsearchOASIS | pass | 0 |  |
| FilecoinOASIS | pass | 0 |  |
| GitcoinPassportOASIS | pass | 0 |  |
| GOMapOASIS | pass | 0 |  |
| InfluxDBOASIS | pass | 0 |  |
| LensV2OASIS | pass | 0 |  |
| LitestreamOASIS | pass | 0 |  |
| LitProtocolOASIS | pass | 0 |  |
| LivepeerOASIS | pass | 0 |  |
| LocalFileOASIS | pass | 0 |  |
| MeilisearchOASIS | pass | 0 |  |
| MemcachedOASIS | pass | 0 |  |
| MongoDBOASIS | pass | 0 |  |
| Neo4jOASIS | pass | 0 |  |
| NextGenSoftware.OASIS.API.Core.ARC.Membrane | pass | 0 |  |
| OpenSearchOASIS | pass | 0 |  |
| PgVectorOASIS | pass | 0 |  |
| PlanetScaleOASIS | pass | 0 |  |
| PLANOASIS | pass | 0 |  |
| PostgreSQLOASIS | pass | 0 |  |
| PouchDBOASIS | pass | 0 |  |
| PrivyOASIS | pass | 0 |  |
| QdrantOASIS | pass | 0 |  |
| RadixOASIS | pass | 0 |  |
| ScyllaDBOASIS | pass | 0 |  |
| SOLIDOASIS | pass | 0 |  |
| SolrOASIS | pass | 0 |  |
| SQLServerDBOASIS | pass | 0 |  |
| StoryProtocolOASIS | pass | 0 |  |
| SurrealDBOASIS | pass | 0 |  |
| TheGraphOASIS | pass | 0 |  |
| TimescaleDBOASIS | pass | 0 |  |
| TypesenseOASIS | pass | 0 |  |
| WeaviateOASIS | pass | 0 |  |
| Web3CoreOASIS | pass | 0 |  |
| WorldIDOASIS | pass | 0 |  |
| WRLD3DOASIS | pass | 0 |  |
| AzureStorageOASIS | crash | -6 | Unhandled exception. System.InvalidOperationException: Could not construct AzureStorageOASIS - no usable constructor. |
| BlueSkyOASIS | crash | 1 | usage: save <guid> <name> \| load <guid> \| delete <guid> \| post <text> |
| CelestiaOASIS | crash | 2 | Set OASIS_CELESTIA_URL and OASIS_CELESTIA_TOKEN (see fixture/start-celestia.sh) and try again. |
| GUNOASIS | crash | -6 | Unhandled exception. System.InvalidOperationException: Could not construct GUNOASIS - no usable constructor. |
| MapboxOASIS | crash | 1 | Enable OASIS_ROUTING_LIVE_TESTS and configure OASIS_MAPBOX_ACCESS_TOKEN. |
| MatrixOASIS | crash | -6 | Unhandled exception. System.InvalidOperationException: Could not construct MatrixOASIS - no usable constructor. |
| Neo4jOASIS2 | crash | 1 | Enable conformance and configure the dedicated Neo4j fixture URI and credentials. |
| NextGenSoftware.OASIS.API.Core.Apollo.Server | crash | -6 | Unhandled exception. System.ComponentModel.Win32Exception (2): An error occurred trying to start process '/usr/local/bin/npm' with working directory '/home/runn |
| OrbitDBOASIS | crash | -6 | Unhandled exception. System.InvalidOperationException: Could not construct OrbitDBOASIS - no usable constructor. |
| TONOASIS | crash | -6 | Unhandled exception. System.InvalidOperationException: Explicit native configuration required: TONOASIS_NODE_EXECUTABLE |
| ArbitrumOASIS | errors-reported | 0 | Is NFT Minted: False, Error in MintNFTAsync method in ArbitrumOASIS while minting nft. Reason: ArbitrumOASIS is not activated; ActivateProvider must succeed bef |
| CouchbaseOASIS | errors-reported | 0 | Activation Result: Failed - CouchbaseOASIS: Cluster has not yet bootstrapped. Call WaitUntilReadyAsync(..) to wait for it to complete. |
| EthereumOASIS | errors-reported | 0 | Transaction performing failed! Reason: Error in SendTransactionAsync method in EthereumOASIS sending transaction. Reason: EthereumOASIS is not activated; Activa |
| MongoOASIS | errors-reported | 0 | ❌ Error: Error in GetAvatarAsync method in AvatarRepository loading Avatar. Reason: System.FormatException: 'testkey' is not a valid 24 digit hex string. |
| MoralisDBOASIS | errors-reported | 0 | Error: Moralis API activation failed. |
| MoralisOASIS | errors-reported | 0 | FAIL  activate: Moralis API activation failed. |
| MotherDuckOASIS | errors-reported | 0 | FAIL: DuckDBOASIS: ActivateProviderAsync failed: DuckDBOpen failed: IO Error: Failed to download extension "motherduck" at URL "http://extensions.duckdb.org/v1. |
| NEAROASIS | errors-reported | 0 | Error: Error activating NEAR provider: NEAR SDK bridge returned no response (exit 1): node:internal/modules/package_json_reader:314 |
| NostrOASIS | errors-reported | 0 | FAIL  activate: NostrOASIS could not reach its store: Nostr storage requires explicit relays, a secret key and a record encryption key. |
| RavenDBOASIS | errors-reported | 0 | FAIL  activate: RavenDBOASIS: Error activating — Value cannot be null. (Parameter 'value') |
| SOLANAOASIS | errors-reported | 0 | [23:09:11] MintNFTAsync Error: SolanaOASIS is not activated; ActivateProvider must succeed before minting. |
| SQLLiteDBOASIS | errors-reported | 0 | Saving failed! Reason: The graph write did not commit: SQLite deletion timestamps must be UTC, or the empty DateTime.MinValue sentinel. |
| TRONOASIS | errors-reported | 0 | Activation: Error activating TRON provider: Invalid URI: The URI is empty. |
| ActivityPubOASIS | needs-backend | 0 | ❌ Activation failed: Error activating ActivityPub provider: Network is unreachable (mastodon.social:443) |
| AlchemyOASIS | needs-backend | 0 | FAIL  activate: Connection refused (eth-mainnet.g.alchemy.com:443) |
| AlgoliaOASIS | needs-backend | 0 | FAIL: AlgoliaOASIS: Error activating — Name or service not known (appid-dsn.algolia.net:443) |
| AlgorandOASIS | needs-backend | 0 | FAIL  activate: AlgorandOASIS: Error activating: Network is unreachable (mainnet-api.algonode.cloud:443) |
| AllProviders | needs-backend | 0 | Unknown Error Occured In OASISBootLoader In Method RegisterProviderInternal. Reason: System.ArgumentException: Neo4j requires an explicit connection string, use |
| AppwriteOASIS | needs-backend | 0 | FAIL  activate: AppwriteOASIS could not reach its store: Connection refused (127.0.0.1:1) |
| AptosOASIS | needs-backend | 0 | Error: Error activating Aptos provider: Error making request to https://api.mainnet.aptoslabs.com/v1 |
| AzureCosmosDBOASIS | needs-backend | -6 | Error Loading Avatar By Email! Reason: Error in EnsureDbSetupAsync in AzureCosmosDBOASIS Provider. Reason: System.Net.Http.HttpRequestException: Connection refu |
| BitcoinOASIS | needs-backend | 0 | Error: Error activating Bitcoin provider: Network is unreachable (blockstream.info:443) |
| CargoOASIS | needs-backend | 0 | Error: Name or service not known (api2.cargo.build:443) |
| CloudflareD1OASIS | needs-backend | 0 | FAIL  activate: CloudflareD1OASIS could not reach its store: Network is unreachable (api.cloudflare.com:443) |
| CloudinaryOASIS | needs-backend | 0 | FAIL: CloudinaryOASIS: Error activating — Connection refused (api.cloudinary.com:443) |
| DatabricksOASIS | needs-backend | 0 | FAIL: DatabricksOASIS: ActivateProviderAsync failed: Name or service not known (dbc-abc.cloud.databricks.com:443) |
| DiscordOASIS | needs-backend | 0 | FAIL  activate: Connection refused (discord.com:443) |
| DruidOASIS | needs-backend | 0 | FAIL: DruidOASIS could not reach its store: Connection refused (localhost:8888) |
| DynamoDBOASIS | needs-backend | 0 | Activation Result: Failed - DynamoDBOASIS: Connection refused (dynamodb.us-east-1.amazonaws.com:443) |
| EclipseOASIS | needs-backend | 0 | FAIL  activate: Unknown Error Occured In SolanaOASIS Provider in ActivateProviderAsync. Reason: System.InvalidOperationException: Solana RPC health check failed |
| ENSOASIS | needs-backend | 0 | FAIL  activate: ENSOASIS activation failed: Network is unreachable (ethereum-rpc.publicnode.com:443) |
| EOSIOOASIS | needs-backend | -6 | Run_SendTransactionAsync-->SendTransactionAsync()-->Failed... |
| FarcasterOASIS | needs-backend | 0 | FAIL  activate: FarcasterOASIS: Error activating provider: Connection refused (api.neynar.com:443) |
| FaunaOASIS | needs-backend | 0 | FAIL  activate: FaunaOASIS: Error activating — Name or service not known (db.fauna.com:443) |
| HoloOASIS | needs-backend | 0 | Error in HoloNETClient.StartConductor method.. Error Details: System.Net.Http.HttpRequestException: Connection refused (github.com:443) |
| InfuraOASIS | needs-backend | 0 | FAIL  activate: Connection refused (mainnet.infura.io:443) |
| LanceDBOASIS | needs-backend | 0 | FAIL: LanceDBOASIS could not reach its store: Name or service not known (db.lancedb.com:443) |
| LayerZeroOASIS | needs-backend | 0 | FAIL  activate: Connection refused (scan.layerzero-api.com:443) |
| LensOASIS | needs-backend | 0 | FAIL  activate: LensOASIS: Error activating provider: Network is unreachable (api.lens.xyz:443) |
| LoomOASIS | needs-backend | 0 | FAIL  activate: LoomOASIS: Error activating provider: Name or service not known (api.loom.com:443) |
| MarqoOASIS | needs-backend | 0 | FAIL: MarqoOASIS could not reach its store: Connection refused (localhost:8882) |
| MilvusOASIS | needs-backend | 0 | FAIL: MilvusOASIS: ActivateProviderAsync failed: Connection refused (localhost:19530) |
| OrionProtocolOASIS | needs-backend | 0 | Error: Error activating OrionProtocolOASIS: Network is unreachable (trade.orionprotocol.io:443) |
| PineconeOASIS | needs-backend | 0 | FAIL: PineconeOASIS could not reach its store: Connection refused (oasis-storage-abc123.svc.us-east-1-aws.pinecone.io:443) |
| PinotOASIS | needs-backend | 0 | FAIL: PinotOASIS could not reach its store: Connection refused (localhost:9000) |
| PolkadotOASIS | needs-backend | 0 | Error: Error activating Polkadot provider: Network is unreachable (rpc.polkadot.io:443) |
| PolybaseOASIS | needs-backend | 0 | FAIL  activate: Connection refused (testnet.polybase.xyz:443) |
| PushProtocolOASIS | needs-backend | 0 | FAIL  activate: Connection refused (backend.epns.io:443) |
| QuestDBOASIS | needs-backend | 0 | FAIL: QuestDBOASIS: Error activating — Failed to connect to 127.0.0.1:8812 |
| RedshiftOASIS | needs-backend | 0 | FAIL: RedshiftOASIS: ActivateProviderAsync failed: Failed to connect to 127.0.0.1:5439 |
| SafeOASIS | needs-backend | 0 | FAIL  activate: Connection refused (api.safe.global:443) |
| SEEDSOASIS | needs-backend | 0 | ❌ Failed to activate SEEDS provider: SEEDSOASIS could not activate its Telos storage transport. Error occured in ActivateProviderAsync method in EOSIOOASIS Prov |
| SuiZkLoginOASIS | needs-backend | 0 | FAIL  activate: Connection refused (fullnode.mainnet.sui.io:443) |
| TelosOASIS | needs-backend | 0 | ✅ Provider Activated: Failed |
| UpstashOASIS | needs-backend | 0 | Activation Result: Failed - UpstashOASIS: Connection refused (test.upstash.io:443) |
| WakuOASIS | needs-backend | 0 | FAIL  activate: Connection refused (localhost:8645) |
| XataOASIS | needs-backend | 0 | FAIL: XataOASIS: ActivateProviderAsync failed: Name or service not known (workspace.region.xata.sh:443) |
| ZillizOASIS | needs-backend | 0 | FAIL: ZillizOASIS: ActivateProviderAsync failed: Name or service not known (in01-abc.aws-us-west-2.vectordb.zillizcloud.com:443) |
| ZkSyncSSOOASIS | needs-backend | 0 | FAIL  activate: Connection refused (mainnet.era.zksync.io:443) |
| AbstractOASIS | needs-config | 0 | FAIL  activate: Error activating AbstractOASIS through Web3CoreOASIS. Reason: The EVM provider requires an RPC URI, private key and deployed contract address. |
| ArweaveOASIS | needs-config | 0 | FAIL  activate: Error occurred in ArweaveOASIS Provider in ActivateProviderAsync. Reason: ArweaveOASIS is a writable storage provider and requires a JWK wallet. |
| AWSOASIS | needs-config | -6 | Unhandled exception. System.ArgumentException: Explicit credentials require an access key and secret key. |
| AztecOASIS | needs-config | 0 | FAIL  activate: AztecOASIS could not reach its store: Aztec storage requires an explicit OasisKv contract, storage account, Kubo endpoint and record encryption  |
| BasechainOASIS | needs-config | 0 | FAIL  activate: Error activating BasechainOASIS through Web3CoreOASIS. Reason: The EVM provider requires an RPC URI, private key and deployed contract address. |
| BerachainOASIS | needs-config | 0 | FAIL  activate: Error activating BerachainOASIS through Web3CoreOASIS. Reason: The EVM provider requires an RPC URI, private key and deployed contract address. |
| BigQueryOASIS | needs-config | 0 | FAIL: BigQueryOASIS: ActivateProviderAsync failed: Your default credentials were not found. To set up Application Default Credentials, see https://cloud.google. |
| BlockStackOASIS | needs-config | 0 | Activate -> Success: False, Message: BlockStackOASIS could not reach its store: BlockStack storage requires an explicit Gaia hub URL, bucket key and record encr |
| BNBChainOASIS | needs-config | 0 | ❌ Provider activation failed: Error activating BNBChainOASIS through Web3CoreOASIS. Reason: The EVM provider requires an RPC URI, private key and deployed contr |
| CardanoOASIS | needs-config | 0 | Error: CardanoOASIS could not reach its store: Cardano storage requires an explicit Blockfrost-compatible API, signing key, Kubo endpoint and record encryption  |
| CeramicOASIS | needs-config | -6 | Unhandled exception. System.InvalidOperationException: CERAMICOASIS_SERVICE_URL is required. |
| CloudflareOASIS | needs-config | 0 | FAIL  activate: CloudflareOASIS could not reach its store: Private storage encryption key must be configured separately from the signing key. |
| ConvexOASIS | needs-config | -6 | Unhandled exception. System.InvalidOperationException: Set CONVEXOASIS_DEPLOYMENTURL and CONVEXOASIS_DEPLOYKEY for the disposable Convex test deployment. |
| CosmosBlockChainOASIS | needs-config | 0 | Error: CosmosBlockChainOASIS could not reach its store: Private storage encryption key must be configured separately from the signing key. |
| DragonflyOASIS | needs-config | 0 | FAIL: DragonflyOASIS could not reach its store: Private storage encryption key must be configured separately from the signing key. |
| ElrondOASIS | needs-config | 0 | ❌ Failed to activate Elrond provider: ElrondOASIS could not reach its store: MultiversX storage requires an explicit proxy, chain id, funded storage account key |
| FantomOASIS | needs-config | 0 | ❌ Provider activation failed: Error activating FantomOASIS through Web3CoreOASIS. Reason: The EVM provider requires an RPC URI, private key and deployed contrac |
| FirebaseOASIS | needs-config | 0 | FAIL  activate: FirebaseOASIS: Error activating provider — An invalid request URI was provided. Either the request URI must be an absolute URI or BaseAddress mu |
| GarnetOASIS | needs-config | 0 | FAIL: GarnetOASIS could not reach its store: Private storage encryption key must be configured separately from the signing key. |
| GoogleCloudOASIS | needs-config | 0 | FAIL  activate: Error activating Google Cloud provider: Your default credentials were not found. To set up Application Default Credentials, see https://cloud.go |
| HashgraphOASIS | needs-config | 0 | Error: HashgraphOASIS could not reach its store: Hedera storage requires an explicit contract, operator, signing key, encryption key and fee configuration. |
| IPFSOASIS | needs-config | 0 | SaveHolon: IPFS selected graph save failed: Private storage encryption key must be configured separately from the signing key. |
| KeyDBOASIS | needs-config | 0 | FAIL: KeyDBOASIS could not reach its store: Private storage encryption key must be configured separately from the signing key. |
| LineaOASIS | needs-config | 0 | Error: Error activating LineaOASIS through Web3CoreOASIS. Reason: The EVM provider requires an RPC URI, private key and deployed contract address. |
| MidenOASIS | needs-config | 0 | FAIL  activate: MidenOASIS could not reach its store: Miden storage requires an explicit node RPC endpoint, storage account, Kubo endpoint and record encryption |
| MinIOOASIS | needs-config | 0 | FAIL: MinIOOASIS could not reach its store: Private storage encryption key must be configured separately from the signing key. |
| MonadOASIS | needs-config | 0 | FAIL  activate: Error activating MonadOASIS through Web3CoreOASIS. Reason: The EVM provider requires an RPC URI, private key and deployed contract address. |
| Neo4jOASIS.Aura | needs-config | -6 | Unhandled exception. System.InvalidOperationException: Set OASIS_AURA_URI to your Aura bolt URI. |
| NeonOASIS | needs-config | -6 | Unhandled exception. System.InvalidOperationException: Set NEONOASIS_CONNECTIONSTRING to the disposable Neon test database. |
| ONION-Protocol | needs-config | -6 | Unhandled exception. System.InvalidOperationException: ONION_SERVICE_URL is required. |
| OptimismOASIS | needs-config | 0 | Error: Error activating OptimismOASIS through Web3CoreOASIS. Reason: The EVM provider requires an RPC URI, private key and deployed contract address. |
| OracleDBOASIS | needs-config | 0 | FAIL  activate: OracleDBOASIS: Error activating provider — ORA-50007: Connection string is not well-formed |
| PocketBaseOASIS | needs-config | 0 | FAIL  activate: PocketBaseOASIS: Error activating provider — An invalid request URI was provided. Either the request URI must be an absolute URI or BaseAddress  |
| PolygonOASIS | needs-config | 0 | Error: Error activating PolygonOASIS through Web3CoreOASIS. Reason: The EVM provider requires an RPC URI, private key and deployed contract address. |
| RedisOASIS | needs-config | 0 | FAIL: RedisOASIS could not reach its store: Private storage encryption key must be configured separately from the signing key. |
| RootstockOASIS | needs-config | 0 | Error: Error activating RootstockOASIS through Web3CoreOASIS. Reason: The EVM provider requires an RPC URI, private key and deployed contract address. |
| ScrollOASIS | needs-config | 0 | Error: Error activating ScrollOASIS through Web3CoreOASIS. Reason: The EVM provider requires an RPC URI, private key and deployed contract address. |
| ScuttlebuttOASIS | needs-config | 0 | ❌ Error in Scuttlebutt Provider Test Harness: Set OASIS_SSB_STORAGE_TOKEN. |
| SeiOASIS | needs-config | 0 | FAIL  activate: Error activating SeiOASIS through Web3CoreOASIS. Reason: The EVM provider requires an RPC URI, private key and deployed contract address. |
| StarknetOASIS | needs-config | 0 | FAIL  activate: StarknetOASIS could not reach its store: Starknet storage requires an explicit RPC, OasisKv contract, deployed storage account key, Kubo endpoin |
| StellarOASIS | needs-config | 0 | FAIL  activate: StellarOASIS could not reach its store: Stellar storage requires an explicit Horizon endpoint, network passphrase, Ed25519 storage key, Kubo end |
| SuiOASIS | needs-config | 0 | Error: SuiOASIS could not reach its store: Private storage encryption key must be configured separately from the signing key. |
| SupabaseOASIS | needs-config | -6 | Unhandled exception. System.InvalidOperationException: Set SUPABASEOASIS_SUPABASEURL and SUPABASEOASIS_APIKEY for the disposable Supabase test project. |
| TablelandOASIS | needs-config | -6 | Unhandled exception. System.InvalidOperationException: TABLELAND_RPC_URL is required. |
| TelegramOASIS | needs-config | 0 | ❌ Test harness error: TELEGRAM_BOT_TOKEN is required. |
| ThreeFoldOASIS | needs-config | 0 | ❌ Error in ThreeFold Provider Test Harness: ThreeFold QSS connection string is required. (Parameter 'connectionString') |
| TursoOASIS | needs-config | 0 | FAIL  activate: TursoOASIS: Error activating provider — An invalid request URI was provided. Either the request URI must be an absolute URI or BaseAddress must  |
| UrbitOASIS | needs-config | 0 | FAIL  activate: UrbitOASIS could not reach its store: UrbitOASIS needs the ship's +code to log in to Eyre. |
| ValKeyOASIS | needs-config | 0 | FAIL: ValKeyOASIS could not reach its store: Private storage encryption key must be configured separately from the signing key. |
| XRPLOASIS | needs-config | 0 | Error: XRPLOASIS could not reach its store: XRPL storage requires an explicit RPC endpoint, Ed25519 storage key, Kubo endpoint and record encryption key. |
| ZcashOASIS | needs-config | 0 | FAIL  activate: ZcashOASIS could not reach its store: Zcash storage requires an explicit storage address, Kubo endpoint and record encryption key. |
| ZkSyncOASIS | needs-config | 0 | Error: Error activating zkSyncOASIS through Web3CoreOASIS. Reason: The EVM provider requires an RPC URI, private key and deployed contract address. |
| SnowflakeOASIS | timeout | timeout | --- Provider Activation --- |
