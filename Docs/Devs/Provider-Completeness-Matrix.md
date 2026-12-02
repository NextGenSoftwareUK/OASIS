# Provider Completeness Matrix

Generated 2026-12-02 by static audit (`Scripts/provider_completeness_audit.py`). Source: every public method in each provider project under `Providers/` (tests, Template and Shared excluded; commented code ignored).

A method is **stub** when its body is short and returns/throws a not-supported/not-implemented/placeholder/simulated/mock/TODO result; otherwise **real**. This is a heuristic: every stub still needs a human verdict of **replace** (backend can do it) or **N/A** (name the backend limitation). Verdicts are recorded in the N/A reasons file as they are made; until then a stub counts as not done.

## Progress: 13358/14413 methods real (258 providers); 1055 stubs to resolve

## Most common stub methods (providers affected)

| Method | Providers |
|---|---|
| DeleteAsync | 65 |
| PutAsync | 65 |
| LoadAvatarDetailByEmailAsync | 54 |
| LoadAvatarDetailByUsernameAsync | 50 |
| ImportAsync | 47 |
| DeleteAvatarByUsernameAsync | 41 |
| DeleteAvatarByEmailAsync | 40 |
| ExportAllAsync | 37 |
| LoadAvatarDetailAsync | 37 |
| ExportAllDataForAvatarByIdAsync | 36 |
| ExportAllDataForAvatarByUsernameAsync | 35 |
| GetAvatarsNearMe | 34 |
| GetHolonsNearMe | 33 |
| ExportAllDataForAvatarByEmailAsync | 31 |
| LoadAllAvatarDetailsAsync | 31 |
| LoadAvatarByEmailAsync | 30 |
| LoadHolonsByMetaDataAsync | 30 |
| SaveAvatarDetailAsync | 30 |
| LoadAllAvatarsAsync | 29 |
| ListKeysAsync | 27 |
| GetAsync | 26 |
| VerifyAsync | 25 |
| DeleteAvatarAsync | 18 |
| DeleteHolonAsync | 18 |
| LoadAvatarByUsernameAsync | 12 |
| SaveHolonsAsync | 11 |
| SaveAvatarAsync | 9 |
| LoadAllHolonsAsync | 9 |
| SearchAsync | 8 |
| DepositAsync | 7 |
| GetTransactionStatusAsync | 7 |
| WithdrawAsync | 7 |
| BurnTokenAsync | 6 |
| GenerateKeyPairAsync | 6 |
| GetBalanceAsync | 6 |
| GetTransactionsAsync | 6 |
| LockTokenAsync | 6 |
| MintTokenAsync | 6 |
| SendTokenAsync | 6 |
| UnlockTokenAsync | 6 |

## Per provider

| Provider | Real/Total | Stubs |
|---|---|---|
| ONION-Protocol (Other) | 26/58 | 32 |
| PolygonIDOASIS (Identity) | 59/89 | 30 |
| WorldIDOASIS (Social) | 43/72 | 29 |
| ConnextOASIS (Blockchain) | 61/88 | 27 |
| FlowOASIS (Blockchain) | 59/86 | 27 |
| TheGraphOASIS (Social) | 42/69 | 27 |
| LayerZeroOASIS (Network) | 43/69 | 26 |
| FhenixOASIS (Blockchain) | 62/86 | 24 |
| PushProtocolOASIS (Network) | 45/69 | 24 |
| StoryProtocolOASIS (Social) | 37/60 | 23 |
| ImmutableZkEVMOASIS (Blockchain) | 56/78 | 22 |
| RoninOASIS (Blockchain) | 56/78 | 22 |
| LivepeerOASIS (Network) | 51/72 | 21 |
| WakuOASIS (Network) | 49/70 | 21 |
| DiscordOASIS (Social) | 49/70 | 21 |
| LitProtocolOASIS (Social) | 40/60 | 20 |
| AkashOASIS (Network) | 53/72 | 19 |
| ENSOASIS (Network) | 54/73 | 19 |
| EclipseOASIS (Network) | 51/70 | 19 |
| LensV2OASIS (Social) | 41/60 | 19 |
| GitcoinPassportOASIS (Network) | 42/60 | 18 |
| PrivyOASIS (Network) | 42/60 | 18 |
| SuiZkLoginOASIS (Network) | 42/60 | 18 |
| ZkSyncSSOOASIS (Network) | 42/60 | 18 |
| AlchemyOASIS (Network) | 43/60 | 17 |
| InfuraOASIS (Network) | 43/60 | 17 |
| SafeOASIS (Network) | 43/60 | 17 |
| EASOASIS (Network) | 51/67 | 16 |
| PolybaseOASIS (Network) | 44/60 | 16 |
| SignProtocolOASIS (Network) | 51/67 | 16 |
| FarcasterOASIS (Social) | 45/61 | 16 |
| ChainLinkOASIS (Blockchain) | 96/111 | 15 |
| TablelandOASIS (Network) | 46/60 | 14 |
| TenderlyOASIS (Network) | 44/58 | 14 |
| BlueSkyOASIS (Social) | 55/69 | 14 |
| DecentralandOASIS (Maps) | 54/67 | 13 |
| UrbitOASIS (Other) | 58/71 | 13 |
| BasechainOASIS (Blockchain) | 48/60 | 12 |
| CelestiaOASIS (Network) | 57/69 | 12 |
| TheSandboxOASIS (Maps) | 60/71 | 11 |
| BiconomyOASIS (Network) | 47/58 | 11 |
| PimlicoOASIS (Network) | 47/58 | 11 |
| XMTPOASIS (Network) | 47/58 | 11 |
| ZeroDevOASIS (Network) | 47/58 | 11 |
| CeramicOASIS (Blockchain) | 50/60 | 10 |
| ENSOffchainOASIS (Identity) | 49/58 | 9 |
| SubqueryOASIS (Network) | 59/68 | 9 |
| AlgorandOASIS (Blockchain) | 67/75 | 8 |
| FilecoinOASIS (Blockchain) | 53/61 | 8 |
| MatrixOASIS (Social) | 61/69 | 8 |
| ActivityPubOASIS (Network) | 66/73 | 7 |
| LoomOASIS (Social) | 53/60 | 7 |
| RitualOASIS (AI) | 62/67 | 5 |
| HolonymOASIS (Identity) | 12/17 | 5 |
| ProofOfHumanityOASIS (Identity) | 11/16 | 5 |
| GOMapOASIS (Maps) | 82/87 | 5 |
| MapLibreOASIS (Maps) | 11/16 | 5 |
| CivicOASIS (Network) | 12/17 | 5 |
| PinataOASIS (Network) | 71/76 | 5 |
| ReclaimProtocolOASIS (Network) | 11/16 | 5 |
| IntelOpenVINOOASIS (Other) | 16/21 | 5 |
| SEEDSOASIS (Other) | 93/98 | 5 |
| Neo4j.Driver.OASIS (Storage) | 301/306 | 5 |
| CloudinaryOASIS (Storage) | 68/73 | 5 |
| SelfProtocolOASIS (Identity) | 11/15 | 4 |
| MoralisStreamsOASIS (Network) | 54/58 | 4 |
| NansenOASIS (Network) | 54/58 | 4 |
| QuickNodeOASIS (Network) | 54/58 | 4 |
| ReservoirOASIS (Network) | 54/58 | 4 |
| ZapperOASIS (Network) | 54/58 | 4 |
| LensOASIS (Social) | 59/63 | 4 |
| BittensorOASIS (AI) | 66/69 | 3 |
| StarknetOASIS (Blockchain) | 93/96 | 3 |
| StellarOASIS (Blockchain) | 24/27 | 3 |
| AnkrOASIS (Network) | 55/58 | 3 |
| BlockscoutOASIS (Network) | 60/63 | 3 |
| CovalentOASIS (Network) | 55/58 | 3 |
| DuneAnalyticsOASIS (Network) | 55/58 | 3 |
| GoldskyOASIS (Network) | 55/58 | 3 |
| AptosOASIS (Blockchain) | 107/109 | 2 |
| AxelarOASIS (Blockchain) | 15/17 | 2 |
| BlockStackOASIS (Blockchain) | 141/143 | 2 |
| CardanoOASIS (Blockchain) | 102/104 | 2 |
| ChainflipOASIS (Blockchain) | 14/16 | 2 |
| EOSIOOASIS (Blockchain) | 221/223 | 2 |
| EigenLayerOASIS (Blockchain) | 65/67 | 2 |
| ElrondOASIS (Blockchain) | 101/103 | 2 |
| EspressoSystemsOASIS (Blockchain) | 65/67 | 2 |
| HyperlaneOASIS (Blockchain) | 14/16 | 2 |
| LayerZeroV2OASIS (Blockchain) | 15/17 | 2 |
| MidenOASIS (Blockchain) | 96/98 | 2 |
| RadixOASIS (Blockchain) | 121/123 | 2 |
| SynapseOASIS (Blockchain) | 14/16 | 2 |
| Web3CoreOASIS (Blockchain) | 149/151 | 2 |
| WormholeOASIS (Blockchain) | 15/17 | 2 |
| ZcashOASIS (Blockchain) | 103/105 | 2 |
| deBridgeOASIS (Blockchain) | 15/17 | 2 |
| AWSS3OASIS (Cloud) | 8/10 | 2 |
| AzureStorageOASIS (Cloud) | 87/89 | 2 |
| GoogleCloudOASIS (Cloud) | 107/109 | 2 |
| NATSJetStreamOASIS (Network) | 11/13 | 2 |
| ThreeFoldOASIS (Network) | 109/111 | 2 |
| ArweaveOASIS (Storage) | 74/76 | 2 |
| ClickHouseOASIS (Storage) | 73/75 | 2 |
| BaseOASIS (Blockchain) | 110/111 | 1 |
| BitcoinOASIS (Blockchain) | 110/111 | 1 |
| MoralisOASIS (Blockchain) | 78/79 | 1 |
| SOLANAOASIS (Blockchain) | 162/163 | 1 |
| DaprOASIS (Other) | 11/12 | 1 |
| SQLLiteDBOASIS (Storage) | 209/210 | 1 |
| GaladrielOASIS (AI) | 58/58 | 0 |
| TestProjects (AI) | 0/0 | 0 |
| AbstractOASIS (Blockchain) | 1/1 | 0 |
| ArbitrumOASIS (Blockchain) | 113/113 | 0 |
| AvalancheOASIS (Blockchain) | 113/113 | 0 |
| AztecOASIS (Blockchain) | 95/95 | 0 |
| BNBChainOASIS (Blockchain) | 98/98 | 0 |
| BerachainOASIS (Blockchain) | 1/1 | 0 |
| ChainlinkFunctionsOASIS (Blockchain) | 58/58 | 0 |
| CosmosBlockChainOASIS (Blockchain) | 76/76 | 0 |
| EthereumOASIS (Blockchain) | 155/155 | 0 |
| FantomOASIS (Blockchain) | 96/96 | 0 |
| GelatoNetworkOASIS (Blockchain) | 58/58 | 0 |
| HashgraphOASIS (Blockchain) | 84/84 | 0 |
| LineaOASIS (Blockchain) | 1/1 | 0 |
| MonadOASIS (Blockchain) | 1/1 | 0 |
| NEAROASIS (Blockchain) | 130/130 | 0 |
| OpenZeppelinDefenderOASIS (Blockchain) | 58/58 | 0 |
| OptimismOASIS (Blockchain) | 96/96 | 0 |
| PolkadotOASIS (Blockchain) | 73/73 | 0 |
| PolygonOASIS (Blockchain) | 2/2 | 0 |
| RootstockOASIS (Blockchain) | 0/0 | 0 |
| ScrollOASIS (Blockchain) | 1/1 | 0 |
| SeiOASIS (Blockchain) | 1/1 | 0 |
| StargateOASIS (Blockchain) | 12/12 | 0 |
| SuiOASIS (Blockchain) | 64/64 | 0 |
| TONOASIS (Blockchain) | 22/22 | 0 |
| TRONOASIS (Blockchain) | 105/105 | 0 |
| TelosOASIS (Blockchain) | 113/113 | 0 |
| XRPLOASIS (Blockchain) | 33/33 | 0 |
| ZkSyncOASIS (Blockchain) | 1/1 | 0 |
| TestProjects (Blockchain) | 0/0 | 0 |
| AWSOASIS (Cloud) | 0/0 | 0 |
| AppwriteOASIS (Cloud) | 58/58 | 0 |
| AzureCosmosDBOASIS (Cloud) | 111/111 | 0 |
| CloudflareD1OASIS (Cloud) | 58/58 | 0 |
| CloudflareOASIS (Cloud) | 9/9 | 0 |
| ConvexOASIS (Cloud) | 13/13 | 0 |
| DynamoDBOASIS (Cloud) | 100/100 | 0 |
| FaunaOASIS (Cloud) | 58/58 | 0 |
| FirebaseOASIS (Cloud) | 58/58 | 0 |
| NeonOASIS (Cloud) | 0/0 | 0 |
| OracleObjectStorageOASIS (Cloud) | 15/15 | 0 |
| PocketBaseOASIS (Cloud) | 58/58 | 0 |
| SupabaseOASIS (Cloud) | 79/79 | 0 |
| TursoOASIS (Cloud) | 68/68 | 0 |
| UpstashOASIS (Cloud) | 67/67 | 0 |
| TestProjects (Cloud) | 0/0 | 0 |
| PrivyServerWalletsOASIS (Identity) | 58/58 | 0 |
| zkPassOASIS (Identity) | 5/5 | 0 |
| TestProjects (Identity) | 0/0 | 0 |
| GoogleMapsOASIS (Maps) | 7/7 | 0 |
| HEREMapsOASIS (Maps) | 5/5 | 0 |
| MapboxOASIS (Maps) | 49/49 | 0 |
| NianticLightshipOASIS (Maps) | 35/35 | 0 |
| ReadyPlayerMeOASIS (Maps) | 58/58 | 0 |
| WRLD3DOASIS (Maps) | 35/35 | 0 |
| TestProjects (Maps) | 0/0 | 0 |
| CeramicOASIS (Network) | 0/0 | 0 |
| HoloOASIS (Network) | 130/130 | 0 |
| HoloOASIS.Desktop (Network) | 0/0 | 0 |
| HoloOASIS.Edge (Network) | 9/9 | 0 |
| HoloOASIS.Unity (Network) | 5/5 | 0 |
| HoloWeb (Network) | 0/0 | 0 |
| HoloWebOASIS (Network) | 0/0 | 0 |
| IPFSOASIS (Network) | 113/113 | 0 |
| MoralisOASIS (Network) | 0/0 | 0 |
| PinataOASIS.TestHarnes (Network) | 0/0 | 0 |
| SOLIDOASIS (Network) | 71/71 | 0 |
| ScuttlebuttOASIS (Network) | 59/59 | 0 |
| TelegramOASIS (Network) | 102/102 | 0 |
| TestProjects (Network) | 0/0 | 0 |
| NextGenSoftware.OASIS.API.Core.ARC.Membrane (Other) | 6/6 | 0 |
| NextGenSoftware.OASIS.API.Core.Apollo.Server (Other) | 2/2 | 0 |
| CargoOASIS (Other) | 7/7 | 0 |
| GUNOASIS (Other) | 59/59 | 0 |
| OrbitDBOASIS (Other) | 59/59 | 0 |
| OrionProtocolOASIS (Other) | 60/60 | 0 |
| PLANOASIS (Other) | 77/77 | 0 |
| TemporalOASIS (Other) | 10/10 | 0 |
| TestProjects (Other) | 0/0 | 0 |
| NostrOASIS (Social) | 15/15 | 0 |
| TestProjects (Social) | 0/0 | 0 |
| AlgoliaOASIS (Storage) | 64/64 | 0 |
| ArangoDBOASIS (Storage) | 64/64 | 0 |
| ArcadeDBOASIS (Storage) | 62/62 | 0 |
| BigQueryOASIS (Storage) | 68/68 | 0 |
| CassandraOASIS (Storage) | 58/58 | 0 |
| ChromaOASIS (Storage) | 60/60 | 0 |
| CockroachDBOASIS (Storage) | 0/0 | 0 |
| CouchDBOASIS (Storage) | 62/62 | 0 |
| CouchbaseOASIS (Storage) | 60/60 | 0 |
| DatabricksOASIS (Storage) | 61/61 | 0 |
| DenoDeployOASIS (Storage) | 5/5 | 0 |
| DragonflyOASIS (Storage) | 0/0 | 0 |
| DruidOASIS (Storage) | 60/60 | 0 |
| DuckDBOASIS (Storage) | 70/70 | 0 |
| EdgeSQLiteOASIS (Storage) | 17/17 | 0 |
| EdgeSQLiteOASIS.UnitTests (Storage) | 0/0 | 0 |
| ElasticsearchOASIS (Storage) | 58/58 | 0 |
| FastlyOASIS (Storage) | 5/5 | 0 |
| FlyIOOASIS (Storage) | 0/0 | 0 |
| GarnetOASIS (Storage) | 0/0 | 0 |
| InfluxDBOASIS (Storage) | 63/63 | 0 |
| KeyDBOASIS (Storage) | 4/4 | 0 |
| LanceDBOASIS (Storage) | 60/60 | 0 |
| LitestreamOASIS (Storage) | 64/64 | 0 |
| LocalFileOASIS (Storage) | 84/84 | 0 |
| MarqoOASIS (Storage) | 60/60 | 0 |
| MeilisearchOASIS (Storage) | 64/64 | 0 |
| MemcachedOASIS (Storage) | 64/64 | 0 |
| MilvusOASIS (Storage) | 60/60 | 0 |
| MinIOOASIS (Storage) | 5/5 | 0 |
| MongoOASIS (Storage) | 229/229 | 0 |
| MongoOASIS.IntegrationTests (Storage) | 6/6 | 0 |
| MotherDuckOASIS (Storage) | 3/3 | 0 |
| Neo4jOASIS (Storage) | 133/133 | 0 |
| Neo4jOASIS.Aura (Storage) | 59/59 | 0 |
| Neo4jOASIS2 (Storage) | 17/17 | 0 |
| NetlifyBlobsOASIS (Storage) | 5/5 | 0 |
| NileOASIS (Storage) | 0/0 | 0 |
| OpenSearchOASIS (Storage) | 66/66 | 0 |
| OracleDBOASIS (Storage) | 107/107 | 0 |
| PgVectorOASIS (Storage) | 62/62 | 0 |
| PineconeOASIS (Storage) | 60/60 | 0 |
| PinotOASIS (Storage) | 60/60 | 0 |
| PlanetScaleOASIS (Storage) | 59/59 | 0 |
| PostgreSQLOASIS (Storage) | 60/60 | 0 |
| PouchDBOASIS (Storage) | 65/65 | 0 |
| QdrantOASIS (Storage) | 60/60 | 0 |
| QuestDBOASIS (Storage) | 64/64 | 0 |
| RavenDBOASIS (Storage) | 58/58 | 0 |
| RedisOASIS (Storage) | 23/23 | 0 |
| RedshiftOASIS (Storage) | 61/61 | 0 |
| SQLServerDBOASIS (Storage) | 85/85 | 0 |
| ScyllaDBOASIS (Storage) | 64/64 | 0 |
| SnowflakeOASIS (Storage) | 61/61 | 0 |
| SolrOASIS (Storage) | 64/64 | 0 |
| SurrealDBOASIS (Storage) | 60/60 | 0 |
| TigrisOASIS (Storage) | 5/5 | 0 |
| TimescaleDBOASIS (Storage) | 0/0 | 0 |
| TypesenseOASIS (Storage) | 64/64 | 0 |
| ValKeyOASIS (Storage) | 0/0 | 0 |
| VercelKVOASIS (Storage) | 5/5 | 0 |
| WeaviateOASIS (Storage) | 59/59 | 0 |
| XataOASIS (Storage) | 60/60 | 0 |
| ZillizOASIS (Storage) | 61/61 | 0 |
| TestProjects (Storage) | 0/0 | 0 |

## Stub methods by provider

- **BittensorOASIS**: DeleteAsync, ImportAsync, PutAsync
- **RitualOASIS**: DeleteAsync, DeleteAvatarAsync, DeleteAvatarByUsernameAsync, PutAsync, SaveAvatarAsync
- **AlgorandOASIS**: DeleteAsync, ExportAllAsync, ExportAllDataForAvatarByEmailAsync, GetAvatarsNearMe, GetHolonsNearMe, ImportAsync, LoadAvatarDetailByEmailAsync, PutAsync
- **AptosOASIS**: DeleteAsync, PutAsync
- **AxelarOASIS**: DeleteAsync, PutAsync
- **BaseOASIS**: GetAvatarsNearMe
- **BasechainOASIS**: ExportAllAsync, ExportAllDataForAvatarByEmailAsync, GetAvatarsNearMe, GetHolonsNearMe, ImportAsync, LoadAllAvatarDetailsAsync, LoadAllAvatarsAsync, LoadAllHolonsAsync, LoadAvatarByEmailAsync, LoadAvatarDetailByEmailAsync, LoadHolonsByMetaDataAsync, SaveAvatarDetailAsync
- **BitcoinOASIS**: DeleteAsync
- **BlockStackOASIS**: DeleteAsync, PutAsync
- **CardanoOASIS**: DeleteAsync, PutAsync
- **CeramicOASIS**: ExportAllDataForAvatarByEmailAsync, GetAvatarsNearMe, GetHolonsNearMe, ImportAsync, LoadAllAvatarDetailsAsync, LoadAllAvatarsAsync, LoadAllHolonsAsync, LoadAvatarByEmailAsync, LoadAvatarDetailByEmailAsync, LoadHolonsByMetaDataAsync
- **ChainLinkOASIS**: BurnNFT, BurnToken, DeleteAsync, DepositAsync, DepositNFTAsync, GetBalance, GetTransactionStatusAsync, GetTransactions, LoadOnChainNFTData, LockToken, MintNFT, MintToken, PutAsync, UnlockToken, WithdrawAsync
- **ChainflipOASIS**: DeleteAsync, PutAsync
- **ConnextOASIS**: BurnToken, BurnTokenAsync, DeleteAsync, DeleteAvatarByEmailAsync, DeleteAvatarByUsernameAsync, DepositAsync, GenerateKeyPair, GenerateKeyPairAsync, GetBalance, GetBalanceAsync, GetTransactionStatusAsync, GetTransactions, GetTransactionsAsync, ImportAsync, LoadAvatarByEmailAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync, LockToken, LockTokenAsync, MintToken, MintTokenAsync, PutAsync, SendToken, SendTokenAsync, UnlockToken, UnlockTokenAsync, WithdrawAsync
- **EOSIOOASIS**: DeleteAsync, PutAsync
- **EigenLayerOASIS**: DeleteAsync, PutAsync
- **ElrondOASIS**: DeleteAsync, PutAsync
- **EspressoSystemsOASIS**: DeleteAsync, PutAsync
- **FhenixOASIS**: BurnTokenAsync, DeleteAsync, DeleteAvatarByEmailAsync, DeleteAvatarByUsernameAsync, DeleteHolonAsync, DepositAsync, ExportAllAsync, ExportAllDataForAvatarByIdAsync, ExportAllDataForAvatarByUsernameAsync, GenerateKeyPairAsync, GetBalanceAsync, GetTransactionStatusAsync, GetTransactionsAsync, ImportAsync, LoadAvatarByEmailAsync, LoadAvatarByUsernameAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync, LockTokenAsync, MintTokenAsync, PutAsync, SendTokenAsync, UnlockTokenAsync, WithdrawAsync
- **FilecoinOASIS**: GetAvatarsNearMe, GetHolonsNearMe, LoadAllAvatarDetailsAsync, LoadAllAvatarsAsync, LoadAvatarByEmailAsync, LoadAvatarDetailByEmailAsync, LoadHolonsByMetaDataAsync, SaveAvatarDetailAsync
- **FlowOASIS**: BurnTokenAsync, DeleteAsync, DeleteAvatarByEmailAsync, DeleteAvatarByUsernameAsync, DeleteHolonAsync, DepositAsync, ExportAllAsync, ExportAllDataForAvatarByIdAsync, ExportAllDataForAvatarByUsernameAsync, GenerateKeyPairAsync, GetAsync, GetBalanceAsync, GetTransactionStatusAsync, GetTransactionsAsync, ImportAsync, ListKeysAsync, LoadAvatarByEmailAsync, LoadAvatarByUsernameAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync, LockTokenAsync, MintTokenAsync, PutAsync, SendTokenAsync, UnlockTokenAsync, VerifyAsync, WithdrawAsync
- **HyperlaneOASIS**: DeleteAsync, PutAsync
- **ImmutableZkEVMOASIS**: BurnTokenAsync, DeleteAvatarByEmailAsync, DeleteAvatarByUsernameAsync, DeleteHolonAsync, DepositAsync, ExportAllAsync, ExportAllDataForAvatarByIdAsync, ExportAllDataForAvatarByUsernameAsync, GenerateKeyPairAsync, GetBalanceAsync, GetTransactionStatusAsync, GetTransactionsAsync, ImportAsync, LoadAvatarByEmailAsync, LoadAvatarByUsernameAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync, LockTokenAsync, MintTokenAsync, SendTokenAsync, UnlockTokenAsync, WithdrawAsync
- **LayerZeroV2OASIS**: DeleteAsync, PutAsync
- **MidenOASIS**: DeleteAsync, PutAsync
- **MoralisOASIS**: BurnNFTAsync
- **RadixOASIS**: DeleteAsync, PutAsync
- **RoninOASIS**: BurnTokenAsync, DeleteAvatarByEmailAsync, DeleteAvatarByUsernameAsync, DeleteHolonAsync, DepositAsync, ExportAllAsync, ExportAllDataForAvatarByIdAsync, ExportAllDataForAvatarByUsernameAsync, GenerateKeyPairAsync, GetBalanceAsync, GetTransactionStatusAsync, GetTransactionsAsync, ImportAsync, LoadAvatarByEmailAsync, LoadAvatarByUsernameAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync, LockTokenAsync, MintTokenAsync, SendTokenAsync, UnlockTokenAsync, WithdrawAsync
- **SOLANAOASIS**: PutAsync
- **StarknetOASIS**: ChainIdFor, DeleteAsync, PutAsync
- **StellarOASIS**: GetAvatarsNearMe, GetHolonsNearMe, Signature
- **SynapseOASIS**: DeleteAsync, PutAsync
- **Web3CoreOASIS**: DeleteAsync, PutAsync
- **WormholeOASIS**: DeleteAsync, PutAsync
- **ZcashOASIS**: DeleteAsync, PutAsync
- **deBridgeOASIS**: DeleteAsync, PutAsync
- **AWSS3OASIS**: DeleteAsync, PutAsync
- **AzureStorageOASIS**: DeleteAsync, PutAsync
- **GoogleCloudOASIS**: DeleteAsync, PutAsync
- **ENSOffchainOASIS**: DeleteAvatarAsync, DeleteAvatarByEmailAsync, DeleteAvatarByUsernameAsync, DeleteHolonAsync, ImportAsync, SaveAvatarAsync, SaveAvatarDetailAsync, SaveHolonAsync, SaveHolonsAsync
- **HolonymOASIS**: DeleteAsync, GetAsync, ListKeysAsync, PutAsync, VerifyAsync
- **PolygonIDOASIS**: BurnToken, BurnTokenAsync, DeleteAsync, DeleteAvatarByEmailAsync, DeleteAvatarByUsernameAsync, DepositAsync, GenerateKeyPair, GenerateKeyPairAsync, GetAsync, GetBalance, GetBalanceAsync, GetTransactionStatusAsync, GetTransactions, GetTransactionsAsync, ImportAsync, ListKeysAsync, LoadAvatarByEmailAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync, LockToken, LockTokenAsync, MintToken, MintTokenAsync, PutAsync, SendToken, SendTokenAsync, UnlockToken, UnlockTokenAsync, VerifyAsync, WithdrawAsync
- **ProofOfHumanityOASIS**: DeleteAsync, GetAsync, ListKeysAsync, PutAsync, VerifyAsync
- **SelfProtocolOASIS**: DeleteAsync, GetAsync, ListKeysAsync, PutAsync
- **DecentralandOASIS**: DeleteAsync, DeleteAvatarAsync, DeleteAvatarByUsernameAsync, DeleteHolonAsync, GetAsync, ImportAsync, ListKeysAsync, PutAsync, SaveAvatarAsync, SaveAvatarDetailAsync, SaveHolonAsync, SaveHolonsAsync, VerifyAsync
- **GOMapOASIS**: DeleteAsync, GetAsync, ListKeysAsync, PutAsync, VerifyAsync
- **MapLibreOASIS**: DeleteAsync, GetAsync, ListKeysAsync, PutAsync, VerifyAsync
- **TheSandboxOASIS**: DeleteAsync, DeleteHolonAsync, GetAsync, ImportAsync, ListKeysAsync, PutAsync, SaveAvatarAsync, SaveAvatarDetailAsync, SaveHolonAsync, SaveHolonsAsync, VerifyAsync
- **ActivityPubOASIS**: LoadAccountBatchAsync, LoadAccountDetailBatchAsync, LoadAllHolonsAsync, LoadAvatarByProviderKeyAsync, LoadAvatarByUsernameAsync, LoadAvatarDetailByUsernameAsync, LoadStatusBatchAsync
- **AkashOASIS**: DeleteAsync, DeleteAvatarByEmailAsync, DeleteAvatarByUsernameAsync, ExportAllAsync, ExportAllDataForAvatarByEmailAsync, ExportAllDataForAvatarByIdAsync, ExportAllDataForAvatarByUsernameAsync, GetAvatarsNearMe, GetHolonsNearMe, ImportAsync, LoadAllAvatarDetailsAsync, LoadAllAvatarsAsync, LoadAvatarByEmailAsync, LoadAvatarDetailAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync, LoadHolonsByMetaDataAsync, PutAsync, SaveAvatarDetailAsync
- **AlchemyOASIS**: DeleteAvatarByEmailAsync, DeleteAvatarByUsernameAsync, ExportAllAsync, ExportAllDataForAvatarByEmailAsync, ExportAllDataForAvatarByIdAsync, ExportAllDataForAvatarByUsernameAsync, GetAvatarsNearMe, GetHolonsNearMe, ImportAsync, LoadAllAvatarDetailsAsync, LoadAllAvatarsAsync, LoadAvatarByEmailAsync, LoadAvatarDetailAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync, LoadHolonsByMetaDataAsync, SaveAvatarDetailAsync
- **AnkrOASIS**: LoadAvatarDetailAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync
- **BiconomyOASIS**: DeleteAvatarByEmailAsync, DeleteAvatarByUsernameAsync, DeleteHolonAsync, ExportAllAsync, ExportAllDataForAvatarByIdAsync, ExportAllDataForAvatarByUsernameAsync, ImportAsync, LoadAvatarByEmailAsync, LoadAvatarByUsernameAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync
- **BlockscoutOASIS**: LoadAvatarDetailAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync
- **CelestiaOASIS**: DeleteAsync, DeleteHolonAsync, ExportAllAsync, ExportAllDataForAvatarByEmailAsync, ExportAllDataForAvatarByIdAsync, ExportAllDataForAvatarByUsernameAsync, GetAvatarsNearMe, GetHolonsNearMe, ImportAsync, LoadHolonsByMetaDataAsync, PutAsync, SearchAsync
- **CivicOASIS**: DeleteAsync, GetAsync, ListKeysAsync, PutAsync, VerifyAsync
- **CovalentOASIS**: LoadAvatarDetailAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync
- **DuneAnalyticsOASIS**: LoadAvatarDetailAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync
- **EASOASIS**: DeleteAsync, DeleteAvatarByEmailAsync, DeleteAvatarByUsernameAsync, DeleteHolonAsync, ExportAllAsync, ExportAllDataForAvatarByIdAsync, ExportAllDataForAvatarByUsernameAsync, GetAsync, ImportAsync, ListKeysAsync, LoadAvatarByEmailAsync, LoadAvatarByUsernameAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync, PutAsync, VerifyAsync
- **ENSOASIS**: DeleteAsync, DeleteAvatarByEmailAsync, DeleteAvatarByUsernameAsync, ExportAllAsync, ExportAllDataForAvatarByEmailAsync, ExportAllDataForAvatarByIdAsync, ExportAllDataForAvatarByUsernameAsync, GetAvatarsNearMe, GetHolonsNearMe, ImportAsync, LoadAllAvatarDetailsAsync, LoadAllAvatarsAsync, LoadAvatarByEmailAsync, LoadAvatarDetailAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync, LoadHolonsByMetaDataAsync, PutAsync, SaveAvatarDetailAsync
- **EclipseOASIS**: DeleteAsync, DeleteAvatarByEmailAsync, DeleteAvatarByUsernameAsync, ExportAllAsync, ExportAllDataForAvatarByEmailAsync, ExportAllDataForAvatarByIdAsync, ExportAllDataForAvatarByUsernameAsync, GetAvatarsNearMe, GetHolonsNearMe, ImportAsync, LoadAllAvatarDetailsAsync, LoadAllAvatarsAsync, LoadAvatarByEmailAsync, LoadAvatarDetailAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync, LoadHolonsByMetaDataAsync, PutAsync, SaveAvatarDetailAsync
- **GitcoinPassportOASIS**: DeleteAvatarAsync, DeleteAvatarByEmailAsync, DeleteAvatarByUsernameAsync, ExportAllAsync, ExportAllDataForAvatarByEmailAsync, ExportAllDataForAvatarByIdAsync, ExportAllDataForAvatarByUsernameAsync, GetAvatarsNearMe, GetHolonsNearMe, ImportAsync, LoadAllAvatarDetailsAsync, LoadAllAvatarsAsync, LoadAllHolonsAsync, LoadAvatarDetailAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync, LoadHolonsByMetaDataAsync, SaveAvatarDetailAsync
- **GoldskyOASIS**: LoadAvatarDetailAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync
- **InfuraOASIS**: DeleteAvatarByEmailAsync, DeleteAvatarByUsernameAsync, ExportAllAsync, ExportAllDataForAvatarByEmailAsync, ExportAllDataForAvatarByIdAsync, ExportAllDataForAvatarByUsernameAsync, GetAvatarsNearMe, GetHolonsNearMe, ImportAsync, LoadAllAvatarDetailsAsync, LoadAllAvatarsAsync, LoadAvatarByEmailAsync, LoadAvatarDetailAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync, LoadHolonsByMetaDataAsync, SaveAvatarDetailAsync
- **LayerZeroOASIS**: DeleteAsync, DeleteAvatarAsync, DeleteAvatarByEmailAsync, DeleteAvatarByUsernameAsync, ExportAllAsync, ExportAllDataForAvatarByEmailAsync, ExportAllDataForAvatarByIdAsync, ExportAllDataForAvatarByUsernameAsync, GetAsync, GetAvatarsNearMe, GetHolonsNearMe, ImportAsync, ListKeysAsync, LoadAllAvatarDetailsAsync, LoadAllAvatarsAsync, LoadAvatarAsync, LoadAvatarByEmailAsync, LoadAvatarByProviderKeyAsync, LoadAvatarByUsernameAsync, LoadAvatarDetailAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync, LoadHolonsByMetaDataAsync, PutAsync, SaveAvatarDetailAsync, VerifyAsync
- **LivepeerOASIS**: DeleteAsync, DeleteAvatarByEmailAsync, DeleteAvatarByUsernameAsync, ExportAllAsync, ExportAllDataForAvatarByEmailAsync, ExportAllDataForAvatarByIdAsync, ExportAllDataForAvatarByUsernameAsync, GetAsync, GetAvatarsNearMe, GetHolonsNearMe, ImportAsync, ListKeysAsync, LoadAllAvatarDetailsAsync, LoadAvatarDetailAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync, LoadHolonsByMetaDataAsync, PutAsync, SaveAvatarDetailAsync, SaveHolonsAsync, VerifyAsync
- **MoralisStreamsOASIS**: LoadAllAvatarsAsync, LoadAvatarDetailAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync
- **NATSJetStreamOASIS**: DeleteAsync, PutAsync
- **NansenOASIS**: LoadAllAvatarsAsync, LoadAvatarDetailAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync
- **PimlicoOASIS**: DeleteAvatarByEmailAsync, DeleteAvatarByUsernameAsync, DeleteHolonAsync, ExportAllAsync, ExportAllDataForAvatarByIdAsync, ExportAllDataForAvatarByUsernameAsync, ImportAsync, LoadAvatarByEmailAsync, LoadAvatarByUsernameAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync
- **PinataOASIS**: DeleteAsync, GetAsync, ListKeysAsync, PutAsync, VerifyAsync
- **PolybaseOASIS**: DeleteAvatarAsync, DeleteAvatarByEmailAsync, DeleteAvatarByUsernameAsync, ExportAllAsync, ExportAllDataForAvatarByEmailAsync, ExportAllDataForAvatarByIdAsync, ExportAllDataForAvatarByUsernameAsync, GetAvatarsNearMe, GetHolonsNearMe, ImportAsync, LoadAllAvatarDetailsAsync, LoadAvatarDetailAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync, LoadHolonsByMetaDataAsync, SaveAvatarDetailAsync
- **PrivyOASIS**: DeleteAvatarAsync, DeleteAvatarByEmailAsync, DeleteAvatarByUsernameAsync, ExportAllAsync, ExportAllDataForAvatarByEmailAsync, ExportAllDataForAvatarByIdAsync, ExportAllDataForAvatarByUsernameAsync, GetAvatarsNearMe, GetHolonsNearMe, ImportAsync, LoadAllAvatarDetailsAsync, LoadAllAvatarsAsync, LoadAvatarDetailAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync, LoadHolonsByMetaDataAsync, LoadHolonsForParentAsync, SaveAvatarDetailAsync
- **PushProtocolOASIS**: DeleteAsync, DeleteAvatarAsync, DeleteAvatarByEmailAsync, DeleteAvatarByUsernameAsync, ExportAllAsync, ExportAllDataForAvatarByEmailAsync, ExportAllDataForAvatarByIdAsync, ExportAllDataForAvatarByUsernameAsync, GetAsync, GetAvatarsNearMe, GetHolonsNearMe, ImportAsync, ListKeysAsync, LoadAllAvatarDetailsAsync, LoadAllAvatarsAsync, LoadAvatarByEmailAsync, LoadAvatarDetailAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync, LoadHolonsByMetaDataAsync, PutAsync, SaveAvatarDetailAsync, SaveHolonsAsync, VerifyAsync
- **QuickNodeOASIS**: LoadAllAvatarsAsync, LoadAvatarDetailAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync
- **ReclaimProtocolOASIS**: DeleteAsync, GetAsync, ListKeysAsync, PutAsync, VerifyAsync
- **ReservoirOASIS**: LoadAllAvatarsAsync, LoadAvatarDetailAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync
- **SafeOASIS**: DeleteAvatarByEmailAsync, DeleteAvatarByUsernameAsync, ExportAllAsync, ExportAllDataForAvatarByEmailAsync, ExportAllDataForAvatarByIdAsync, ExportAllDataForAvatarByUsernameAsync, GetAvatarsNearMe, GetHolonsNearMe, ImportAsync, LoadAllAvatarDetailsAsync, LoadAllAvatarsAsync, LoadAvatarByEmailAsync, LoadAvatarDetailAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync, LoadHolonsByMetaDataAsync, SaveAvatarDetailAsync
- **SignProtocolOASIS**: DeleteAsync, DeleteAvatarByEmailAsync, DeleteAvatarByUsernameAsync, DeleteHolonAsync, ExportAllAsync, ExportAllDataForAvatarByIdAsync, ExportAllDataForAvatarByUsernameAsync, GetAsync, ImportAsync, ListKeysAsync, LoadAvatarByEmailAsync, LoadAvatarByUsernameAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync, PutAsync, VerifyAsync
- **SubqueryOASIS**: DeleteAsync, GetAsync, ListKeysAsync, LoadAllAvatarsAsync, LoadAvatarDetailAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync, PutAsync, VerifyAsync
- **SuiZkLoginOASIS**: DeleteAvatarAsync, DeleteAvatarByEmailAsync, DeleteAvatarByUsernameAsync, ExportAllAsync, ExportAllDataForAvatarByEmailAsync, ExportAllDataForAvatarByIdAsync, ExportAllDataForAvatarByUsernameAsync, GetAvatarsNearMe, GetHolonsNearMe, ImportAsync, LoadAllAvatarDetailsAsync, LoadAllAvatarsAsync, LoadAllHolonsAsync, LoadAvatarDetailAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync, LoadHolonsByMetaDataAsync, SaveAvatarDetailAsync
- **TablelandOASIS**: DeleteAvatarByEmailAsync, DeleteAvatarByUsernameAsync, ExportAllAsync, ExportAllDataForAvatarByEmailAsync, ExportAllDataForAvatarByIdAsync, ExportAllDataForAvatarByUsernameAsync, GetAvatarsNearMe, GetHolonsNearMe, ImportAsync, LoadAllAvatarDetailsAsync, LoadAvatarDetailAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync, SaveAvatarDetailAsync
- **TenderlyOASIS**: DeleteAvatarAsync, DeleteAvatarByEmailAsync, DeleteAvatarByUsernameAsync, DeleteHolonAsync, ExportAllDataForAvatarByEmailAsync, ExportAllDataForAvatarByIdAsync, LoadAllAvatarDetailsAsync, LoadAllAvatarsAsync, LoadAvatarAsync, LoadAvatarDetailAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync, SaveAvatarAsync, SaveAvatarDetailAsync
- **ThreeFoldOASIS**: DeleteAsync, PutAsync
- **WakuOASIS**: DeleteAsync, DeleteAvatarByEmailAsync, DeleteAvatarByUsernameAsync, ExportAllAsync, ExportAllDataForAvatarByEmailAsync, ExportAllDataForAvatarByIdAsync, ExportAllDataForAvatarByUsernameAsync, GetAsync, GetAvatarsNearMe, GetHolonsNearMe, ImportAsync, ListKeysAsync, LoadAllAvatarDetailsAsync, LoadAvatarDetailAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync, LoadHolonsByMetaDataAsync, PutAsync, SaveAvatarDetailAsync, SaveHolonsAsync, VerifyAsync
- **XMTPOASIS**: DeleteAvatarByEmailAsync, DeleteAvatarByUsernameAsync, DeleteHolonAsync, ExportAllAsync, ExportAllDataForAvatarByIdAsync, ExportAllDataForAvatarByUsernameAsync, ImportAsync, LoadAvatarByEmailAsync, LoadAvatarByUsernameAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync
- **ZapperOASIS**: LoadAllAvatarsAsync, LoadAvatarDetailAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync
- **ZeroDevOASIS**: DeleteAvatarByEmailAsync, DeleteAvatarByUsernameAsync, DeleteHolonAsync, ExportAllAsync, ExportAllDataForAvatarByIdAsync, ExportAllDataForAvatarByUsernameAsync, ImportAsync, LoadAvatarByEmailAsync, LoadAvatarByUsernameAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync
- **ZkSyncSSOOASIS**: DeleteAvatarAsync, DeleteAvatarByEmailAsync, DeleteAvatarByUsernameAsync, ExportAllAsync, ExportAllDataForAvatarByEmailAsync, ExportAllDataForAvatarByIdAsync, ExportAllDataForAvatarByUsernameAsync, GetAvatarsNearMe, GetHolonsNearMe, ImportAsync, LoadAllAvatarDetailsAsync, LoadAllAvatarsAsync, LoadAllHolonsAsync, LoadAvatarDetailAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync, LoadHolonsByMetaDataAsync, SaveAvatarDetailAsync
- **DaprOASIS**: ListKeysAsync
- **IntelOpenVINOOASIS**: DeleteAsync, GetAsync, ListKeysAsync, PutAsync, VerifyAsync
- **ONION-Protocol**: DeleteAvatarByEmail, DeleteAvatarByEmailAsync, DeleteAvatarByUsername, DeleteAvatarByUsernameAsync, ExportAll, ExportAllAsync, ExportAllDataForAvatarByEmail, ExportAllDataForAvatarByEmailAsync, ExportAllDataForAvatarById, ExportAllDataForAvatarByIdAsync, ExportAllDataForAvatarByUsername, ExportAllDataForAvatarByUsernameAsync, Import, ImportAsync, LoadAllAvatarDetails, LoadAllAvatarDetailsAsync, LoadAvatarDetail, LoadAvatarDetailAsync, LoadAvatarDetailByEmail, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsername, LoadAvatarDetailByUsernameAsync, LoadHolonsByMetaData, LoadHolonsByMetaDataAsync, LoadHolonsForParent, LoadHolonsForParentAsync, SaveAvatarDetail, SaveAvatarDetailAsync, SaveHolons, SaveHolonsAsync, Search, SearchAsync
- **SEEDSOASIS**: DeleteAsync, GetAsync, ListKeysAsync, PutAsync, VerifyAsync
- **UrbitOASIS**: DeleteAsync, DeleteAvatarByEmailAsync, DeleteAvatarByUsernameAsync, GetAsync, ListKeysAsync, LoadAllAvatarDetailsAsync, LoadAvatarAsync, LoadAvatarDetailAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync, PutAsync, SaveAvatarDetailAsync, VerifyAsync
- **BlueSkyOASIS**: DeleteAsync, DeleteAvatarAsync, DeleteAvatarByEmailAsync, DeleteAvatarByUsernameAsync, ExportAllDataForAvatarByEmailAsync, GetAvatarsNearMe, GetHolonsNearMe, ImportAsync, LoadAllAvatarDetailsAsync, LoadAllAvatarsAsync, LoadAvatarByEmailAsync, LoadAvatarDetailByEmailAsync, LoadHolonsByMetaDataAsync, PutAsync
- **DiscordOASIS**: DeleteAsync, DeleteAvatarByEmailAsync, ExportAllAsync, ExportAllDataForAvatarByEmailAsync, ExportAllDataForAvatarByIdAsync, ExportAllDataForAvatarByUsernameAsync, GetAsync, GetAvatarsNearMe, GetHolonsNearMe, ImportAsync, ListKeysAsync, LoadAllAvatarDetailsAsync, LoadAllHolonsAsync, LoadAvatarDetailAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync, LoadHolonsByMetaDataAsync, PutAsync, SaveAvatarDetailAsync, SearchAsync, VerifyAsync
- **FarcasterOASIS**: ExportAllAsync, ExportAllDataForAvatarByEmailAsync, ExportAllDataForAvatarByIdAsync, ExportAllDataForAvatarByUsernameAsync, GetAvatarsNearMe, GetHolonsNearMe, ImportAsync, LoadAllAvatarDetailsAsync, LoadAllAvatarsAsync, LoadAvatarByEmailAsync, LoadAvatarDetailAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync, LoadHolonsByMetaDataAsync, LoadHolonsForParentAsync, SearchAsync
- **LensOASIS**: ExportAllDataForAvatarByEmailAsync, GetAvatarsNearMe, GetHolonsNearMe, LoadAvatarByEmailAsync
- **LensV2OASIS**: DeleteAvatarAsync, DeleteAvatarByEmailAsync, DeleteAvatarByUsernameAsync, ExportAllAsync, ExportAllDataForAvatarByEmailAsync, ExportAllDataForAvatarByIdAsync, ExportAllDataForAvatarByUsernameAsync, GetAvatarsNearMe, GetHolonsNearMe, ImportAsync, LoadAllAvatarDetailsAsync, LoadAllAvatarsAsync, LoadAllHolonsAsync, LoadAvatarDetailAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync, LoadHolonsByMetaDataAsync, SaveAvatarDetailAsync, SaveHolonsAsync
- **LitProtocolOASIS**: DeleteAvatarAsync, DeleteAvatarByEmailAsync, DeleteAvatarByUsernameAsync, ExportAllAsync, ExportAllDataForAvatarByEmailAsync, ExportAllDataForAvatarByIdAsync, ExportAllDataForAvatarByUsernameAsync, GetAvatarsNearMe, GetHolonsNearMe, ImportAsync, LoadAllAvatarDetailsAsync, LoadAllAvatarsAsync, LoadAvatarByEmailAsync, LoadAvatarDetailAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync, LoadHolonsByMetaDataAsync, SaveAvatarAsync, SaveAvatarDetailAsync, SearchAsync
- **LoomOASIS**: DeleteAvatarAsync, DeleteAvatarByEmailAsync, DeleteAvatarByUsernameAsync, GetAvatarsNearMe, GetHolonsNearMe, ImportAsync, LoadHolonsByMetaDataAsync
- **MatrixOASIS**: DeleteAsync, GetAvatarsNearMe, GetHolonsNearMe, ImportAsync, LoadAllAvatarDetailsAsync, LoadAllAvatarsAsync, LoadHolonsByMetaDataAsync, PutAsync
- **StoryProtocolOASIS**: DeleteAvatarAsync, DeleteAvatarByEmailAsync, DeleteAvatarByUsernameAsync, DeleteHolonAsync, ExportAllAsync, ExportAllDataForAvatarByEmailAsync, ExportAllDataForAvatarByIdAsync, ExportAllDataForAvatarByUsernameAsync, GetAvatarsNearMe, GetHolonsNearMe, ImportAsync, LoadAllAvatarDetailsAsync, LoadAllAvatarsAsync, LoadAvatarByEmailAsync, LoadAvatarDetailAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync, LoadHolonsByMetaDataAsync, SaveAvatarAsync, SaveAvatarDetailAsync, SaveHolonAsync, SaveHolonsAsync, SearchAsync
- **TheGraphOASIS**: DeleteAsync, DeleteAvatarAsync, DeleteAvatarByEmailAsync, DeleteAvatarByUsernameAsync, DeleteHolonAsync, ExportAllAsync, ExportAllDataForAvatarByEmailAsync, ExportAllDataForAvatarByIdAsync, ExportAllDataForAvatarByUsernameAsync, GetAsync, GetAvatarsNearMe, GetHolonsNearMe, ImportAsync, ListKeysAsync, LoadAllAvatarDetailsAsync, LoadAvatarByEmailAsync, LoadAvatarDetailAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync, LoadHolonsByMetaDataAsync, PutAsync, SaveAvatarAsync, SaveAvatarDetailAsync, SaveHolonAsync, SaveHolonsAsync, SearchAsync, VerifyAsync
- **WorldIDOASIS**: DeleteAsync, DeleteAvatarAsync, DeleteAvatarByEmailAsync, DeleteAvatarByUsernameAsync, DeleteHolonAsync, ExportAllAsync, ExportAllDataForAvatarByEmailAsync, ExportAllDataForAvatarByIdAsync, ExportAllDataForAvatarByUsernameAsync, GetAsync, GetAvatarsNearMe, GetHolonsNearMe, ImportAsync, ListKeysAsync, LoadAllAvatarDetailsAsync, LoadAllAvatarsAsync, LoadAllHolonsAsync, LoadAvatarByEmailAsync, LoadAvatarDetailAsync, LoadAvatarDetailByEmailAsync, LoadAvatarDetailByUsernameAsync, LoadHolonsByMetaDataAsync, PutAsync, SaveAvatarAsync, SaveAvatarDetailAsync, SaveHolonAsync, SaveHolonsAsync, SearchAsync, VerifyAsync
- **Neo4j.Driver.OASIS**: CheckVersionRange, IsRoutingUri, IsSimpleUriScheme, NextDouble, ToDouble
- **ArweaveOASIS**: DeleteAsync, PutAsync
- **ClickHouseOASIS**: DeleteAsync, PutAsync
- **CloudinaryOASIS**: DeleteAsync, GetAsync, ListKeysAsync, PutAsync, VerifyAsync
- **SQLLiteDBOASIS**: WriteJson
