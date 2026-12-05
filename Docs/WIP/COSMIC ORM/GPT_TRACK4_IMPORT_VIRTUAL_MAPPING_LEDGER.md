# Track 4 native import and virtual mapping — Mira (GPT)

The master roadmap on `origin/master` lists **240/240 provider projects** with an exact name match against the provider project files in Development `d69e473b8f`. No provider is excluded from this inventory. The older Phase 2 matrix uses a broader 248-project scan.

| Measure | Done/total | Evidence |
| --- | --- | --- |
| Master provider inventory | 240/240 | Exact provider project name match |
| Caller-supplied native import registration on Development | 63/240 | `NativeImportReaders.SupportedTypes` mapped to project names |
| LocalFile and Litestream provider integration checks | 3/3 | Real JSON and SQLite files, zero skipped |
| Direct virtual query declarations on the working branch | 47/240 | Project-local provider declarations of `INativeDataQueryProvider`. Inherited adapters and evidence excluded from this count. |
| Real acceptance for both capabilities | Pending reconciliation | Registration and source matches receive no acceptance credit |
| Caller-supplied native import registration on the working branch | 64/240 | LocalFileOASIS registered and tested at the provider boundary |

- 2026-12-04 — Mira (GPT) claimed LocalFileOASIS in `80524d3c13`. The isolated branch adds native JSON file reading and virtual mapping through the existing provider registry. The claims log records provider-specific virtual mapping work after the three-provider baseline. Existing receipts need reconciliation before publishing a verified total.
- 2026-12-04 — Mira (GPT) confirmed the Track 4 transfer and the restored roadmap on Development. LocalFileOASIS passed 2/2 isolated integration tests, with 0 skipped. The tests cover discovery, stable keys, paging, virtual filtering and projection, duplicate identities, and file-name validation. Hosted acceptance remains open.

- 2026-12-04 — Mira (GPT) recorded LocalFile native CI [47473060411](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47473060411). Development batch `0852b3d72e` and master documentation `a9296e1566` are published.
- 2026-12-04 — Mira (GPT) claimed Azure Cosmos DB acceptance in `88210da87d`. Its existing projection interface inherits the native query contract. The new emulator check exercises filtering, projection, import-key identity and unchanged source data. It runs on the work branch under the CI-first rule.

- 2026-12-04 — Mira (GPT) recorded Litestream native CI [47473060420](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47473060420). Both first-batch providers have passing native CI.
- 2026-12-04 — Mira (GPT) claimed JetStream in `e89a502bf4`. The reader uses stored-message requests with no consumer or acknowledgements. Branch CI verifies published payloads, ordering, stable keys and unchanged stream state. Windows build outputs were removed after each batch. The one worktree and pinned source dependencies are retained for continuing Track 4.

- 2026-12-04 — Mira (GPT) claimed Tigris virtual mapping in `1896c526ca`. Tigris delegates virtual reads to its existing S3 reader. The real S3 protocol fixture verifies the same key and projected field across Tigris, MinIO and AWS S3 adapters. Hosted Tigris acceptance is separate.
- 2026-12-04 — Mira (GPT) reviewed EdgeSQLiteOASIS under `173e3850da`. The project owns Edge Runtime synchronization state and journals. Its internal journal has no application-data import or virtual query obligation. The provider inventory retains its row. [EdgeSQLite package guide](https://github.com/NextGenSoftwareUK/OASIS/blob/0852b3d72efa18aa950cbdf7cb3cdc48474236c9/Providers/Storage/NextGenSoftware.OASIS.API.Providers.EdgeSQLiteOASIS/README.md)

| Provider project | Import registered on Development | Track 4 audit owner |
| --- | --- | --- |
| AWSOASIS | Yes | Open | Mira (GPT) |
| AWSS3OASIS | Yes | Open | Mira (GPT) |
| AbstractOASIS | Open | Open | Mira (GPT) |
| ActivityPubOASIS | Yes | Yes | Mira (GPT) |
| AkashOASIS | Open | Open | Mira (GPT) |
| AlchemyOASIS | Open | Open | Mira (GPT) |
| AlgoliaOASIS | Open | Open | Mira (GPT) |
| AlgorandOASIS | Open | Open | Mira (GPT) |
| AnkrOASIS | Open | Open | Mira (GPT) |
| AppwriteOASIS | Open | Open | Mira (GPT) |
| AptosOASIS | Open | Open | Mira (GPT) |
| ArangoDBOASIS | Yes | Yes | Mira (GPT) |
| ArbitrumOASIS | Open | Open | Mira (GPT) |
| ArcadeDBOASIS | Yes | Yes | Mira (GPT) |
| ArweaveOASIS | Yes | Yes | Mira (GPT) |
| AvalancheOASIS | Open | Open | Mira (GPT) |
| AxelarOASIS | Open | Open | Mira (GPT) |
| AztecOASIS | Open | Open | Mira (GPT) |
| AzureCosmosDBOASIS | Yes | Open | Mira (GPT) |
| AzureStorageOASIS | Yes | Yes | Mira (GPT) |
| BNBChainOASIS | Open | Open | Mira (GPT) |
| BaseOASIS | Open | Open | Mira (GPT) |
| BasechainOASIS | Open | Open | Mira (GPT) |
| BerachainOASIS | Open | Open | Mira (GPT) |
| BiconomyOASIS | Open | Open | Mira (GPT) |
| BigQueryOASIS | Yes | Yes | Mira (GPT) |
| BitcoinOASIS | Open | Open | Mira (GPT) |
| BittensorOASIS | Open | Open | Mira (GPT) |
| BlockStackOASIS | Open | Open | Mira (GPT) |
| BlockscoutOASIS | Open | Open | Mira (GPT) |
| BlueSkyOASIS | Open | Open | Mira (GPT) |
| CardanoOASIS | Open | Open | Mira (GPT) |
| CargoOASIS | Open | Open | Mira (GPT) |
| CassandraOASIS | Yes | Yes | Mira (GPT) |
| CelestiaOASIS | Open | Open | Mira (GPT) |
| CeramicOASIS | Open | Open | Mira (GPT) |
| ChainLinkOASIS | Open | Open | Mira (GPT) |
| ChainflipOASIS | Open | Open | Mira (GPT) |
| ChainlinkFunctionsOASIS | Open | Open | Mira (GPT) |
| ChromaOASIS | Yes | Yes | Mira (GPT) |
| CivicOASIS | Open | Open | Mira (GPT) |
| ClickHouseOASIS | Yes | Yes | Mira (GPT) |
| CloudflareD1OASIS | Open | Open | Mira (GPT) |
| CloudflareOASIS | Open | Open | Mira (GPT) |
| CloudinaryOASIS | Open | Open | Mira (GPT) |
| CockroachDBOASIS | Yes | Open | Mira (GPT) |
| ConnextOASIS | Open | Open | Mira (GPT) |
| ConvexOASIS | Open | Open | Mira (GPT) |
| CosmosBlockChainOASIS | Open | Open | Mira (GPT) |
| CouchDBOASIS | Yes | Yes | Mira (GPT) |
| CouchbaseOASIS | Yes | Yes | Mira (GPT) |
| CovalentOASIS | Open | Open | Mira (GPT) |
| DaprOASIS | Open | Open | Mira (GPT) |
| DatabricksOASIS | Open | Open | Mira (GPT) |
| DecentralandOASIS | Open | Open | Mira (GPT) |
| DenoDeployOASIS | Open | Open | Mira (GPT) |
| DiscordOASIS | Open | Open | Mira (GPT) |
| DragonflyOASIS | Yes | Open | Mira (GPT) |
| DruidOASIS | Open | Open | Mira (GPT) |
| DuckDBOASIS | Yes | Open | Mira (GPT) |
| DuneAnalyticsOASIS | Open | Open | Mira (GPT) |
| DynamoDBOASIS | Yes | Yes | Mira (GPT) |
| EASOASIS | Open | Open | Mira (GPT) |
| ENSOASIS | Open | Open | Mira (GPT) |
| ENSOffchainOASIS | Open | Open | Mira (GPT) |
| EOSIOOASIS | Open | Open | Mira (GPT) |
| EclipseOASIS | Open | Open | Mira (GPT) |
| EdgeSQLiteOASIS | Excluded: internal Edge sync journal | Excluded: internal Edge sync journal | Mira (GPT) |
| EigenLayerOASIS | Open | Open | Mira (GPT) |
| ElasticsearchOASIS | Yes | Yes | Mira (GPT) |
| ElrondOASIS | Open | Open | Mira (GPT) |
| EspressoSystemsOASIS | Open | Open | Mira (GPT) |
| EthereumOASIS | Open | Open | Mira (GPT) |
| FantomOASIS | Open | Open | Mira (GPT) |
| FarcasterOASIS | Open | Open | Mira (GPT) |
| FastlyOASIS | Open | Open | Mira (GPT) |
| FaunaOASIS | Open | Open | Mira (GPT) |
| FhenixOASIS | Open | Open | Mira (GPT) |
| FilecoinOASIS | Open | Open | Mira (GPT) |
| FirebaseOASIS | Yes | Yes | Mira (GPT) |
| FlowOASIS | Open | Open | Mira (GPT) |
| FlyIOOASIS | Yes | Open | Mira (GPT) |
| GOMapOASIS | Open | Open | Mira (GPT) |
| GUNOASIS | Open | Open | Mira (GPT) |
| GaladrielOASIS | Open | Open | Mira (GPT) |
| GarnetOASIS | Yes | Open | Mira (GPT) |
| GelatoNetworkOASIS | Open | Open | Mira (GPT) |
| GitcoinPassportOASIS | Open | Open | Mira (GPT) |
| GoldskyOASIS | Open | Open | Mira (GPT) |
| GoogleCloudOASIS | Yes | Yes | Mira (GPT) |
| GoogleMapsOASIS | Open | Open | Mira (GPT) |
| HEREMapsOASIS | Open | Open | Mira (GPT) |
| HashgraphOASIS | Open | Open | Mira (GPT) |
| HoloOASIS | Open | Open | Mira (GPT) |
| HoloOASIS.Desktop | Open | Open | Mira (GPT) |
| HoloOASIS.Edge | Open | Open | Mira (GPT) |
| HoloOASIS.Unity | Open | Open | Mira (GPT) |
| HolonymOASIS | Open | Open | Mira (GPT) |
| HyperlaneOASIS | Open | Open | Mira (GPT) |
| IPFSOASIS | Yes | Yes | Mira (GPT) |
| ImmutableZkEVMOASIS | Open | Open | Mira (GPT) |
| InfluxDBOASIS | Yes | Yes | Mira (GPT) |
| InfuraOASIS | Open | Open | Mira (GPT) |
| IntelOpenVINOOASIS | Open | Open | Mira (GPT) |
| KeyDBOASIS | Yes | Open | Mira (GPT) |
| LanceDBOASIS | Open | Open | Mira (GPT) |
| LayerZeroOASIS | Open | Open | Mira (GPT) |
| LayerZeroV2OASIS | Open | Open | Mira (GPT) |
| LensOASIS | Open | Open | Mira (GPT) |
| LensV2OASIS | Open | Open | Mira (GPT) |
| LineaOASIS | Open | Open | Mira (GPT) |
| LitProtocolOASIS | Open | Open | Mira (GPT) |
| LitestreamOASIS | Yes | Yes | Mira (GPT) |
| LivepeerOASIS | Open | Open | Mira (GPT) |
| LocalFileOASIS | Open | Yes | Mira (GPT) |
| LoomOASIS | Open | Open | Mira (GPT) |
| MapLibreOASIS | Open | Open | Mira (GPT) |
| MapboxOASIS | Open | Open | Mira (GPT) |
| MarqoOASIS | Open | Open | Mira (GPT) |
| MatrixOASIS | Open | Open | Mira (GPT) |
| MeilisearchOASIS | Yes | Yes | Mira (GPT) |
| MemcachedOASIS | Open | Open | Mira (GPT) |
| MidenOASIS | Open | Open | Mira (GPT) |
| MilvusOASIS | Yes | Yes | Mira (GPT) |
| MinIOOASIS | Yes | Open | Mira (GPT) |
| MonadOASIS | Open | Open | Mira (GPT) |
| MongoDBOASIS | Yes | Yes | Mira (GPT) |
| MoralisOASIS | Open | Open | Mira (GPT) |
| MoralisStreamsOASIS | Open | Open | Mira (GPT) |
| MotherDuckOASIS | Open | Open | Mira (GPT) |
| NATSJetStreamOASIS | Open | Open | Mira (GPT) |
| NEAROASIS | Open | Open | Mira (GPT) |
| NansenOASIS | Open | Open | Mira (GPT) |
| Neo4jOASIS | Yes | Yes | Mira (GPT) |
| Neo4jOASIS.Aura | Open | Open | Mira (GPT) |
| Neo4jOASIS2 | Open | Open | Mira (GPT) |
| NeonOASIS | Yes | Open | Mira (GPT) |
| NetlifyBlobsOASIS | Open | Open | Mira (GPT) |
| NianticLightshipOASIS | Open | Open | Mira (GPT) |
| NileOASIS | Yes | Open | Mira (GPT) |
| NostrOASIS | Open | Open | Mira (GPT) |
| ONION-Protocol | Open | Open | Mira (GPT) |
| OpenSearchOASIS | Yes | Yes | Mira (GPT) |
| OpenZeppelinDefenderOASIS | Open | Open | Mira (GPT) |
| OptimismOASIS | Open | Open | Mira (GPT) |
| OracleDBOASIS | Yes | Yes | Mira (GPT) |
| OracleObjectStorageOASIS | Open | Open | Mira (GPT) |
| OrbitDBOASIS | Open | Open | Mira (GPT) |
| OrionProtocolOASIS | Open | Open | Mira (GPT) |
| PLANOASIS | Open | Open | Mira (GPT) |
| PgVectorOASIS | Yes | Open | Mira (GPT) |
| PimlicoOASIS | Open | Open | Mira (GPT) |
| PinataOASIS | Open | Open | Mira (GPT) |
| PineconeOASIS | Yes | Yes | Mira (GPT) |
| PinotOASIS | Open | Open | Mira (GPT) |
| PlanetScaleOASIS | Yes | Yes | Mira (GPT) |
| PocketBaseOASIS | Yes | Yes | Mira (GPT) |
| PolkadotOASIS | Open | Open | Mira (GPT) |
| PolybaseOASIS | Open | Open | Mira (GPT) |
| PolygonIDOASIS | Open | Open | Mira (GPT) |
| PolygonOASIS | Open | Open | Mira (GPT) |
| PostgreSQLOASIS | Yes | Open | Mira (GPT) |
| PouchDBOASIS | Yes | Yes | Mira (GPT) |
| PrivyOASIS | Open | Open | Mira (GPT) |
| PrivyServerWalletsOASIS | Open | Open | Mira (GPT) |
| ProofOfHumanityOASIS | Open | Open | Mira (GPT) |
| ProviderNameOASIS | Open | Open | Mira (GPT) |
| PushProtocolOASIS | Open | Open | Mira (GPT) |
| QdrantOASIS | Yes | Yes | Mira (GPT) |
| QuestDBOASIS | Yes | Yes | Mira (GPT) |
| QuickNodeOASIS | Open | Open | Mira (GPT) |
| RadixOASIS | Open | Open | Mira (GPT) |
| RavenDBOASIS | Yes | Yes | Mira (GPT) |
| ReadyPlayerMeOASIS | Open | Open | Mira (GPT) |
| ReclaimProtocolOASIS | Open | Open | Mira (GPT) |
| RedisOASIS | Yes | Yes | Mira (GPT) |
| RedshiftOASIS | Open | Open | Mira (GPT) |
| ReservoirOASIS | Open | Open | Mira (GPT) |
| RitualOASIS | Open | Open | Mira (GPT) |
| RoninOASIS | Open | Open | Mira (GPT) |
| RootstockOASIS | Open | Open | Mira (GPT) |
| SEEDSOASIS | Open | Open | Mira (GPT) |
| SOLANAOASIS | Yes | Yes | Mira (GPT) |
| SOLIDOASIS | Yes | Yes | Mira (GPT) |
| SQLLiteDBOASIS | Yes | Yes | Mira (GPT) |
| SQLServerDBOASIS | Yes | Yes | Mira (GPT) |
| SafeOASIS | Open | Open | Mira (GPT) |
| ScrollOASIS | Open | Open | Mira (GPT) |
| ScuttlebuttOASIS | Open | Open | Mira (GPT) |
| ScyllaDBOASIS | Yes | Yes | Mira (GPT) |
| SeiOASIS | Open | Open | Mira (GPT) |
| SelfProtocolOASIS | Open | Open | Mira (GPT) |
| SignProtocolOASIS | Open | Open | Mira (GPT) |
| SnowflakeOASIS | Open | Open | Mira (GPT) |
| SolrOASIS | Yes | Yes | Mira (GPT) |
| StargateOASIS | Open | Open | Mira (GPT) |
| StarknetOASIS | Open | Open | Mira (GPT) |
| StellarOASIS | Open | Open | Mira (GPT) |
| StoryProtocolOASIS | Open | Open | Mira (GPT) |
| SubqueryOASIS | Open | Open | Mira (GPT) |
| SuiOASIS | Open | Open | Mira (GPT) |
| SuiZkLoginOASIS | Open | Open | Mira (GPT) |
| SupabaseOASIS | Yes | Yes | Mira (GPT) |
| SurrealDBOASIS | Yes | Yes | Mira (GPT) |
| SynapseOASIS | Open | Open | Mira (GPT) |
| TONOASIS | Open | Open | Mira (GPT) |
| TRONOASIS | Open | Open | Mira (GPT) |
| TablelandOASIS | Open | Open | Mira (GPT) |
| TelegramOASIS | Open | Open | Mira (GPT) |
| TelosOASIS | Open | Open | Mira (GPT) |
| TemporalOASIS | Open | Open | Mira (GPT) |
| TenderlyOASIS | Open | Open | Mira (GPT) |
| TheGraphOASIS | Open | Open | Mira (GPT) |
| TheSandboxOASIS | Open | Open | Mira (GPT) |
| ThreeFoldOASIS | Open | Open | Mira (GPT) |
| TigrisOASIS | Yes | Open | Mira (GPT) |
| TimescaleDBOASIS | Yes | Open | Mira (GPT) |
| TursoOASIS | Yes | Yes | Mira (GPT) |
| TypesenseOASIS | Yes | Yes | Mira (GPT) |
| UpstashOASIS | Yes | Yes | Mira (GPT) |
| UrbitOASIS | Open | Open | Mira (GPT) |
| ValKeyOASIS | Yes | Open | Mira (GPT) |
| VercelKVOASIS | Yes | Yes | Mira (GPT) |
| WRLD3DOASIS | Open | Open | Mira (GPT) |
| WakuOASIS | Open | Open | Mira (GPT) |
| WeaviateOASIS | Yes | Yes | Mira (GPT) |
| Web3CoreOASIS | Open | Open | Mira (GPT) |
| WorldIDOASIS | Open | Open | Mira (GPT) |
| WormholeOASIS | Open | Open | Mira (GPT) |
| XMTPOASIS | Open | Open | Mira (GPT) |
| XRPLOASIS | Open | Open | Mira (GPT) |
| XataOASIS | Open | Open | Mira (GPT) |
| ZapperOASIS | Open | Open | Mira (GPT) |
| ZcashOASIS | Open | Open | Mira (GPT) |
| ZeroDevOASIS | Open | Open | Mira (GPT) |
| ZillizOASIS | Yes | Yes | Mira (GPT) |
| ZkSyncOASIS | Open | Open | Mira (GPT) |
| ZkSyncSSOOASIS | Open | Open | Mira (GPT) |
| deBridgeOASIS | Open | Open | Mira (GPT) |
| zkPassOASIS | Open | Open | Mira (GPT) |
