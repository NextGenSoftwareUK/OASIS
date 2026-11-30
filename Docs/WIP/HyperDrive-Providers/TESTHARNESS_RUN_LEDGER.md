# Provider TestHarness run ledger

Runs passing: **26/172** (baseline, 2026-11-30, run 46446747887).

Every harness runs in CI (`.github/workflows/provider-testharness-run.yml`, `Scripts/CI/run_testharnesses.py`) inside a
loopback-only network namespace, so none can reach or write to a real remote service. Classification is heuristic: it
reads exit codes and output text.

**Correction (2026-11-30):** until commit 448233eb the `provider-testharness-build` gate only restored the harnesses and
never compiled them. The first real gate build is run 46446750970 (7m17s, 0 errors).

## Open work, in order

1. Start local backends as CI service containers for the `needs-backend` rows.
2. Provider bugs: null references in place of a configuration error (EOSIO activation; Arbitrum, Ethereum and Solana mint).
3. Runner: give harnesses that call `Console.ReadKey` a terminal.
4. Harnesses that cannot construct their provider ("no usable constructor"): decide the provider-side construction contract.
5. Rows that need accounts or keys: see `PROVIDER-API-KEYS-2026-11-30` in ACTIONS-FOR-DAVID.

## Summary

| Status | Count | Meaning |
|---|---|---|
| pass | 26 | Exit 0 with no error text (offline: proves the program runs, not that a live backend works) |
| crash | 60 | Non-zero exit or unhandled exception |
| errors-reported | 28 | Ran, but reported an error |
| needs-config | 29 | Stops for missing configuration or credentials, or fails with a null reference after that |
| needs-backend | 28 | Cannot reach a server (no backend is started yet) |
| timeout | 1 | Did not finish in 45 s |

## Harnesses

| Harness | Status | Exit | First error line |
|---|---|---|---|
| AkashOASIS | pass | 0 |  |
| AlchemyOASIS | pass | 0 |  |
| CassandraOASIS | pass | 0 |  |
| COSMOSOASIS | pass | 0 |  |
| DiscordOASIS | pass | 0 |  |
| FilecoinOASIS | pass | 0 |  |
| GitcoinPassportOASIS | pass | 0 |  |
| GOMapOASIS | pass | 0 |  |
| InfuraOASIS | pass | 0 |  |
| LayerZeroOASIS | pass | 0 |  |
| LensV2OASIS | pass | 0 |  |
| LitProtocolOASIS | pass | 0 |  |
| LivepeerOASIS | pass | 0 |  |
| Neo4jOASIS | pass | 0 |  |
| NextGenSoftware.OASIS.API.Core.ARC.Membrane | pass | 0 |  |
| PolybaseOASIS | pass | 0 |  |
| PrivyOASIS | pass | 0 |  |
| PushProtocolOASIS | pass | 0 |  |
| RadixOASIS | pass | 0 |  |
| SafeOASIS | pass | 0 |  |
| StoryProtocolOASIS | pass | 0 |  |
| SuiZkLoginOASIS | pass | 0 |  |
| TheGraphOASIS | pass | 0 |  |
| Web3CoreOASIS | pass | 0 |  |
| WorldIDOASIS | pass | 0 |  |
| ZkSyncSSOOASIS | pass | 0 |  |
| ActivityPubOASIS | crash | -6 | ❌ Activation failed: Error activating ActivityPub provider: Resource temporarily unavailable (mastodon.social:443) |
| AlgoliaOASIS | crash | -6 | FAIL: AlgoliaOASIS: Error activating — Resource temporarily unavailable (appid-dsn.algolia.net:443) |
| AptosOASIS | crash | -6 | Activation Result: Failed |
| AvalancheOASIS | crash | -6 | Unhandled exception. System.InvalidOperationException: Cannot read keys when either application does not have a console or when console input has been |
| AWSOASIS | crash | -6 | Unhandled exception. System.ArgumentException: Explicit credentials require an access key and secret key. |
| AzureStorageOASIS | crash | -6 | Unhandled exception. System.InvalidOperationException: Could not construct AzureStorageOASIS - no usable constructor. |
| BaseOASIS | crash | -6 | Unhandled exception. System.InvalidOperationException: Cannot read keys when either application does not have a console or when console input has been |
| BigQueryOASIS | crash | -6 | FAIL: BigQueryOASIS: ActivateProviderAsync failed: Your default credentials were not found. To set up Application Default Credentials, see https://clo |
| BitcoinOASIS | crash | -6 | Activation Result: Failed |
| BlockStackOASIS | crash | -6 | Activate -> Success: False, Message: BlockStackOASIS could not reach its store: BlockStack storage requires an explicit Gaia hub URL, bucket key and r |
| BlueSkyOASIS | crash | 1 | usage: save <guid> <name> / load <guid> / delete <guid> / post <text> |
| CardanoOASIS | crash | -6 | Activation Result: Failed |
| CelestiaOASIS | crash | 2 | Set OASIS_CELESTIA_URL and OASIS_CELESTIA_TOKEN (see fixture/start-celestia.sh) and try again. |
| ChainLinkOASIS | crash | -6 | Unhandled exception. System.InvalidOperationException: Cannot read keys when either application does not have a console or when console input has been |
| CloudinaryOASIS | crash | -6 | FAIL: CloudinaryOASIS: Error activating — Resource temporarily unavailable (api.cloudinary.com:443) |
| ConvexOASIS | crash | -6 | Unhandled exception. System.InvalidOperationException: Set CONVEXOASIS_DEPLOYMENTURL and CONVEXOASIS_DEPLOYKEY for the disposable Convex test deployme |
| CosmosBlockChainOASIS | crash | -6 | Activation Result: Failed |
| CouchbaseOASIS | crash | -6 | Activation Result: Failed - CouchbaseOASIS: Cluster has not yet bootstrapped. Call WaitUntilReadyAsync(..) to wait for it to complete. |
| DatabricksOASIS | crash | -6 | FAIL: DatabricksOASIS: ActivateProviderAsync failed: Resource temporarily unavailable (dbc-abc.cloud.databricks.com:443) |
| DuckDBOASIS | crash | -6 | Unhandled exception. System.InvalidOperationException: Cannot read keys when either application does not have a console or when console input has been |
| DynamoDBOASIS | crash | -6 | Activation Result: Failed - DynamoDBOASIS: Resource temporarily unavailable (dynamodb.us-east-1.amazonaws.com:443) |
| GUNOASIS | crash | -6 | Unhandled exception. System.InvalidOperationException: Could not construct GUNOASIS - no usable constructor. |
| HashgraphOASIS | crash | -6 | Activation Result: Failed |
| LanceDBOASIS | crash | -6 | FAIL: LanceDBOASIS could not reach its store: Resource temporarily unavailable (db.lancedb.com:443) |
| LineaOASIS | crash | -6 | Activation Result: Failed |
| LitestreamOASIS | crash | -6 | Unhandled exception. System.InvalidOperationException: Cannot read keys when either application does not have a console or when console input has been |
| LocalFileOASIS | crash | -6 | Unhandled exception. System.InvalidOperationException: Cannot read keys when either application does not have a console or when console input has been |
| MapboxOASIS | crash | 1 | Enable OASIS_ROUTING_LIVE_TESTS and configure OASIS_MAPBOX_ACCESS_TOKEN. |
| MatrixOASIS | crash | -6 | Unhandled exception. System.InvalidOperationException: Could not construct MatrixOASIS - no usable constructor. |
| MemcachedOASIS | crash | -6 | FAIL: MemcachedOASIS: Error activating — Memcached read failed: Failed to create socket. 127.0.0.1:11211 |
| MoralisDBOASIS | crash | -6 | Activation Result: Failed |
| MotherDuckOASIS | crash | -6 | FAIL: DuckDBOASIS: ActivateProviderAsync failed: DuckDBOpen failed: IO Error: Failed to download extension "motherduck" at URL "http://extensions.duck |
| NEAROASIS | crash | -6 | Activation Result: Failed |
| Neo4jOASIS.Aura | crash | -6 | Unhandled exception. System.InvalidOperationException: Set OASIS_AURA_URI to your Aura bolt URI. |
| Neo4jOASIS2 | crash | 1 | Enable conformance and configure the dedicated Neo4j fixture URI and credentials. |
| NeonOASIS | crash | -6 | Unhandled exception. System.InvalidOperationException: Set NEONOASIS_CONNECTIONSTRING to the disposable Neon test database. |
| NextGenSoftware.OASIS.API.Core.Apollo.Server | crash | -6 | Unhandled exception. System.ComponentModel.Win32Exception (2): An error occurred trying to start process '/usr/local/bin/npm' with working directory ' |
| OptimismOASIS | crash | -6 | Activation Result: Failed |
| OrbitDBOASIS | crash | -6 | Unhandled exception. System.InvalidOperationException: Could not construct OrbitDBOASIS - no usable constructor. |
| OrionProtocolOASIS | crash | -6 | Activation Result: Failed |
| PgVectorOASIS | crash | -6 | FAIL: PgVectorOASIS: ActivateProviderAsync failed: Failed to connect to 127.0.0.1:5432 |
| PineconeOASIS | crash | -6 | FAIL: PineconeOASIS could not reach its store: Resource temporarily unavailable (oasis-storage-abc123.svc.us-east-1-aws.pinecone.io:443) |
| PLANOASIS | crash | -6 | Unhandled exception. System.InvalidOperationException: Cannot read keys when either application does not have a console or when console input has been |
| PolkadotOASIS | crash | -6 | Activation Result: Failed |
| PolygonOASIS | crash | -6 | Activation Result: Failed |
| QuestDBOASIS | crash | -6 | FAIL: QuestDBOASIS: Error activating — Failed to connect to 127.0.0.1:8812 |
| RedshiftOASIS | crash | -6 | FAIL: RedshiftOASIS: ActivateProviderAsync failed: Failed to connect to 127.0.0.1:5439 |
| RootstockOASIS | crash | -6 | Activation Result: Failed |
| ScrollOASIS | crash | -6 | Activation Result: Failed |
| ScuttlebuttOASIS | crash | -6 | ❌ Error in Scuttlebutt Provider Test Harness: Set OASIS_SSB_STORAGE_TOKEN. |
| SOLIDOASIS | crash | -6 | Unhandled exception. System.InvalidOperationException: Cannot read keys when either application does not have a console or when console input has been |
| SuiOASIS | crash | -6 | Activation Result: Failed |
| TimescaleDBOASIS | crash | -6 | Activation Result: Failed - PostgreSQLOASIS: Error activating provider — Failed to connect to 127.0.0.1:5432 |
| TONOASIS | crash | -6 | Unhandled exception. System.InvalidOperationException: Explicit native configuration required: TONOASIS_NODE_EXECUTABLE |
| UpstashOASIS | crash | -6 | Activation Result: Failed - UpstashOASIS: Resource temporarily unavailable (test.upstash.io:443) |
| WRLD3DOASIS | crash | -6 | Unhandled exception. System.InvalidOperationException: Cannot read keys when either application does not have a console or when console input has been |
| XataOASIS | crash | -6 | FAIL: XataOASIS: ActivateProviderAsync failed: Resource temporarily unavailable (workspace.region.xata.sh:443) |
| XRPLOASIS | crash | -6 | Activation Result: Failed |
| ZillizOASIS | crash | -6 | FAIL: ZillizOASIS: ActivateProviderAsync failed: Resource temporarily unavailable (in01-abc.aws-us-west-2.vectordb.zillizcloud.com:443) |
| ZkSyncOASIS | crash | -6 | Activation Result: Failed |
| AlgorandOASIS | errors-reported | 0 | FAIL  activate: AlgorandOASIS: Error activating: Resource temporarily unavailable (mainnet-api.algonode.cloud:443) |
| ArweaveOASIS | errors-reported | 0 | FAIL  activate: Error occurred in ArweaveOASIS Provider in ActivateProviderAsync. Reason: ArweaveOASIS is a writable storage provider and requires a J |
| AztecOASIS | errors-reported | 0 | FAIL  activate: AztecOASIS could not reach its store: Aztec storage requires an explicit OasisKv contract, storage account, Kubo endpoint and record e |
| CargoOASIS | errors-reported | 0 | Error: Resource temporarily unavailable (api2.cargo.build:443) |
| CloudflareD1OASIS | errors-reported | 0 | FAIL  activate: CloudflareD1OASIS could not reach its store: Resource temporarily unavailable (api.cloudflare.com:443) |
| CockroachDBOASIS | errors-reported | 0 | FAIL  activate: PostgreSQLOASIS: Error activating provider — Format of the initialization string does not conform to specification starting at index 0 |
| EclipseOASIS | errors-reported | 0 | FAIL  activate: Unknown Error Occured In SolanaOASIS Provider in ActivateProviderAsync. Reason: System.InvalidOperationException: Solana RPC health ch |
| ElrondOASIS | errors-reported | 0 | ❌ Failed to activate Elrond provider: ElrondOASIS could not reach its store: MultiversX storage requires an explicit proxy, chain id, funded storage a |
| ENSOASIS | errors-reported | 0 | FAIL  activate: ENSOASIS activation failed: Resource temporarily unavailable (ethereum-rpc.publicnode.com:443) |
| FarcasterOASIS | errors-reported | 0 | FAIL  activate: FarcasterOASIS: Error activating provider: Resource temporarily unavailable (api.neynar.com:443) |
| FaunaOASIS | errors-reported | 0 | FAIL  activate: FaunaOASIS: Error activating — Resource temporarily unavailable (db.fauna.com:443) |
| GoogleCloudOASIS | errors-reported | 0 | FAIL  activate: Error activating Google Cloud provider: Your default credentials were not found. To set up Application Default Credentials, see https: |
| LensOASIS | errors-reported | 0 | FAIL  activate: LensOASIS: Error activating provider: Resource temporarily unavailable (api.lens.xyz:443) |
| LoomOASIS | errors-reported | 0 | FAIL  activate: LoomOASIS: Error activating provider: Resource temporarily unavailable (api.loom.com:443) |
| MidenOASIS | errors-reported | 0 | FAIL  activate: MidenOASIS could not reach its store: Miden storage requires an explicit node RPC endpoint, storage account, Kubo endpoint and record  |
| MoralisOASIS | errors-reported | 0 | FAIL  activate: Moralis API activation failed. |
| NostrOASIS | errors-reported | 0 | FAIL  activate: NostrOASIS could not reach its store: Nostr storage requires explicit relays, a secret key and a record encryption key. |
| PlanetScaleOASIS | errors-reported | 0 | FAIL  activate: PlanetScaleOASIS: Error activating provider — Format of the initialization string does not conform to specification starting at index  |
| PostgreSQLOASIS | errors-reported | 0 | FAIL  activate: PostgreSQLOASIS: Error activating provider — Format of the initialization string does not conform to specification starting at index 0 |
| RavenDBOASIS | errors-reported | 0 | FAIL  activate: RavenDBOASIS: Error activating — Value cannot be null. (Parameter 'value') |
| SQLLiteDBOASIS | errors-reported | 0 | Saving failed! Reason: The graph write did not commit. |
| SQLServerDBOASIS | errors-reported | 0 | FAIL  activate: SQLServerDBOASIS: Error activating provider — Format of the initialization string does not conform to specification starting at index  |
| StarknetOASIS | errors-reported | 0 | FAIL  activate: StarknetOASIS could not reach its store: Starknet storage requires an explicit RPC, OasisKv contract, deployed storage account key, Ku |
| StellarOASIS | errors-reported | 0 | FAIL  activate: StellarOASIS could not reach its store: Stellar storage requires an explicit Horizon endpoint, network passphrase, Ed25519 storage key |
| SurrealDBOASIS | errors-reported | 0 | FAIL  activate: SurrealDBOASIS: Error activating — Invalid URI: The format of the URI could not be determined. |
| TRONOASIS | errors-reported | 0 | Activation: Error activating TRON provider: Invalid URI: The URI is empty. |
| UrbitOASIS | errors-reported | 0 | FAIL  activate: UrbitOASIS could not reach its store: UrbitOASIS needs the ship's +code to log in to Eyre. |
| ZcashOASIS | errors-reported | 0 | FAIL  activate: ZcashOASIS could not reach its store: Zcash storage requires an explicit storage address, Kubo endpoint and record encryption key. |
| AbstractOASIS | needs-config | 0 | FAIL  activate: Error activating AbstractOASIS through Web3CoreOASIS. Reason: The EVM provider requires an RPC URI, private key and deployed contract  |
| ArbitrumOASIS | needs-config | 0 | Is NFT Minted: False, Error in MintNFTAsync method in ArbitrumOASIS while minting nft. Reason: Object reference not set to an instance of an object. |
| BasechainOASIS | needs-config | 0 | FAIL  activate: Error activating BasechainOASIS through Web3CoreOASIS. Reason: The EVM provider requires an RPC URI, private key and deployed contract |
| BerachainOASIS | needs-config | 0 | FAIL  activate: Error activating BerachainOASIS through Web3CoreOASIS. Reason: The EVM provider requires an RPC URI, private key and deployed contract |
| BNBChainOASIS | needs-config | 0 | ❌ Provider activation failed: Error activating BNBChainOASIS through Web3CoreOASIS. Reason: The EVM provider requires an RPC URI, private key and depl |
| CeramicOASIS | needs-config | -6 | Unhandled exception. System.InvalidOperationException: CERAMICOASIS_SERVICE_URL is required. |
| CloudflareOASIS | needs-config | 0 | FAIL  activate: CloudflareOASIS could not reach its store: Private storage encryption key must be configured separately from the signing key. |
| DragonflyOASIS | needs-config | -6 | FAIL: DragonflyOASIS could not reach its store: Private storage encryption key must be configured separately from the signing key. |
| EOSIOOASIS | needs-config | -6 | Unhandled exception. System.NullReferenceException: Object reference not set to an instance of an object. |
| EthereumOASIS | needs-config | 0 | Transaction performing failed! Reason: Error in SendTransactionAsync method in EthereumOASIS sending transaction. Reason: Object reference not set to  |
| FantomOASIS | needs-config | 0 | ❌ Provider activation failed: Error activating FantomOASIS through Web3CoreOASIS. Reason: The EVM provider requires an RPC URI, private key and deploy |
| FirebaseOASIS | needs-config | 0 | FAIL  activate: FirebaseOASIS: Error activating provider — An invalid request URI was provided. Either the request URI must be an absolute URI or Base |
| GarnetOASIS | needs-config | -6 | FAIL: GarnetOASIS could not reach its store: Private storage encryption key must be configured separately from the signing key. |
| IPFSOASIS | needs-config | 0 | SaveHolon: IPFS selected graph save failed: Private storage encryption key must be configured separately from the signing key. |
| KeyDBOASIS | needs-config | -6 | FAIL: KeyDBOASIS could not reach its store: Private storage encryption key must be configured separately from the signing key. |
| MinIOOASIS | needs-config | -6 | FAIL: MinIOOASIS could not reach its store: Private storage encryption key must be configured separately from the signing key. |
| MonadOASIS | needs-config | 0 | FAIL  activate: Error activating MonadOASIS through Web3CoreOASIS. Reason: The EVM provider requires an RPC URI, private key and deployed contract add |
| ONION-Protocol | needs-config | -6 | Unhandled exception. System.InvalidOperationException: ONION_SERVICE_URL is required. |
| OracleDBOASIS | needs-config | 0 | FAIL  activate: OracleDBOASIS: Error activating provider — ORA-50007: Connection string is not well-formed |
| PocketBaseOASIS | needs-config | 0 | FAIL  activate: PocketBaseOASIS: Error activating provider — An invalid request URI was provided. Either the request URI must be an absolute URI or Ba |
| RedisOASIS | needs-config | -6 | FAIL: RedisOASIS could not reach its store: Private storage encryption key must be configured separately from the signing key. |
| SeiOASIS | needs-config | 0 | FAIL  activate: Error activating SeiOASIS through Web3CoreOASIS. Reason: The EVM provider requires an RPC URI, private key and deployed contract addre |
| SOLANAOASIS | needs-config | 0 | [15:17:03] MintNFTAsync Error: Object reference not set to an instance of an object. |
| SupabaseOASIS | needs-config | -6 | Unhandled exception. System.InvalidOperationException: Set SUPABASEOASIS_SUPABASEURL and SUPABASEOASIS_APIKEY for the disposable Supabase test project |
| TablelandOASIS | needs-config | -6 | Unhandled exception. System.InvalidOperationException: TABLELAND_RPC_URL is required. |
| TelegramOASIS | needs-config | -6 | ❌ Test harness error: TELEGRAM_BOT_TOKEN is required. |
| ThreeFoldOASIS | needs-config | -6 | ❌ Error in ThreeFold Provider Test Harness: ThreeFold QSS connection string is required. (Parameter 'connectionString') |
| TursoOASIS | needs-config | 0 | FAIL  activate: TursoOASIS: Error activating provider — An invalid request URI was provided. Either the request URI must be an absolute URI or BaseAdd |
| ValKeyOASIS | needs-config | -6 | FAIL: ValKeyOASIS could not reach its store: Private storage encryption key must be configured separately from the signing key. |
| AllProviders | needs-backend | timeout | Unknown Error Occured In OASISBootLoader In Method RegisterProviderInternal. Reason: System.ArgumentException: Neo4j requires an explicit connection s |
| AppwriteOASIS | needs-backend | 0 | FAIL  activate: AppwriteOASIS could not reach its store: Connection refused (127.0.0.1:1) |
| ArangoDBOASIS | needs-backend | -6 | FAIL: ArangoDBOASIS: Error activating — Connection refused (localhost:8529) |
| ArcadeDBOASIS | needs-backend | -6 | FAIL: ArcadeDBOASIS: ActivateProviderAsync failed: Connection refused (localhost:2480) |
| AzureCosmosDBOASIS | needs-backend | -6 | Error Loading Avatar By Email! Reason: Error in EnsureDbSetupAsync in AzureCosmosDBOASIS Provider. Reason: System.Net.Http.HttpRequestException: Conne |
| ChromaOASIS | needs-backend | -6 | FAIL: ChromaOASIS: ActivateProviderAsync failed: Connection refused (localhost:8000) |
| ClickHouseOASIS | needs-backend | -6 | FAIL: ClickHouseOASIS: Error activating — Connection refused (localhost:8123) |
| CouchDBOASIS | needs-backend | -6 | FAIL: CouchDBOASIS: ActivateProviderAsync failed: Connection refused (localhost:5984) |
| DruidOASIS | needs-backend | -6 | FAIL: DruidOASIS could not reach its store: Connection refused (localhost:8888) |
| ElasticsearchOASIS | needs-backend | -6 | Activation Result: Failed - ElasticsearchOASIS: Connection refused (localhost:9200) |
| HoloOASIS | needs-backend | 0 | Error in HoloNETClient.StartConductor method.. Error Details: System.Net.Http.HttpRequestException: Resource temporarily unavailable (github.com:443) |
| InfluxDBOASIS | needs-backend | -6 | Activation Result: Failed - InfluxDBOASIS: Connection refused (localhost:8086) |
| MarqoOASIS | needs-backend | -6 | FAIL: MarqoOASIS could not reach its store: Connection refused (localhost:8882) |
| MeilisearchOASIS | needs-backend | -6 | FAIL: MeilisearchOASIS: Error activating — Connection refused (localhost:7700) |
| MilvusOASIS | needs-backend | -6 | FAIL: MilvusOASIS: ActivateProviderAsync failed: Connection refused (localhost:19530) |
| MongoDBOASIS | needs-backend | -6 | Activation Result: Failed |
| MongoOASIS | needs-backend | -6 | ❌ Error: Mongo activation failed: A timeout occurred after 9999ms selecting a server using CompositeServerSelector{ Selectors = WritableServerSelector |
| OpenSearchOASIS | needs-backend | -6 | FAIL: OpenSearchOASIS: Error activating — Connection refused (localhost:9200) |
| PinotOASIS | needs-backend | -6 | FAIL: PinotOASIS could not reach its store: Connection refused (localhost:9000) |
| PouchDBOASIS | needs-backend | -6 | FAIL: PouchDBOASIS: Error activating — Connection refused (localhost:5984) |
| QdrantOASIS | needs-backend | -6 | Activation Result: Failed - QdrantOASIS: Connection refused (localhost:6333) |
| ScyllaDBOASIS | needs-backend | -6 | FAIL: ScyllaDBOASIS: Error activating — All hosts tried for query failed (tried 127.0.0.1:9042: SocketException 'Connection refused') |
| SEEDSOASIS | needs-backend | 0 | ❌ Failed to activate SEEDS provider: SEEDSOASIS could not activate its Telos storage transport. Error occured in ActivateProviderAsync method in EOSIO |
| SolrOASIS | needs-backend | -6 | FAIL: SolrOASIS: Error activating — Connection refused (localhost:8983) |
| TelosOASIS | needs-backend | -6 | ✅ Provider Activated: Failed |
| TypesenseOASIS | needs-backend | -6 | FAIL: TypesenseOASIS: Error activating — Connection refused (localhost:8108) |
| WakuOASIS | needs-backend | 0 | FAIL  activate: Connection refused (localhost:8645) |
| WeaviateOASIS | needs-backend | -6 | Activation Result: Failed - WeaviateOASIS: Connection refused (localhost:8080) |
| SnowflakeOASIS | timeout | timeout | --- Provider Activation --- |
