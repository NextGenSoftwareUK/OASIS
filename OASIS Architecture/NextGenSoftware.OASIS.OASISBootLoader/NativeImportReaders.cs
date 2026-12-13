using NextGenSoftware.OASIS.API.Providers.SynapseOASIS;
using NextGenSoftware.OASIS.API.Providers.GoldskyOASIS;
using NextGenSoftware.OASIS.API.Providers.ProofOfHumanityOASIS;
using NextGenSoftware.OASIS.API.Providers.PushProtocolOASIS;
using NextGenSoftware.OASIS.API.Providers.ENSOffchainOASIS;
using NextGenSoftware.OASIS.API.Providers.WorldIDOASIS;
using NextGenSoftware.OASIS.API.Providers.SuiZkLoginOASIS;
using NextGenSoftware.OASIS.API.Providers.PolygonIDOASIS;
using NextGenSoftware.OASIS.API.Providers.TheSandboxOASIS;
using NextGenSoftware.OASIS.API.Providers.ChainlinkFunctionsOASIS;
using NextGenSoftware.OASIS.API.Providers.BiconomyOASIS;
using NextGenSoftware.OASIS.API.Providers.CloudinaryOASIS;
using NextGenSoftware.OASIS.API.Providers.LitProtocolOASIS;
using NextGenSoftware.OASIS.API.Providers.PimlicoOASIS;
using NextGenSoftware.OASIS.API.Providers.ZeroDevOASIS;
using NextGenSoftware.OASIS.API.Providers.XMTPOASIS;
using NextGenSoftware.OASIS.API.Providers.ReservoirOASIS;
using NextGenSoftware.OASIS.API.Providers.MidenOASIS;
using NextGenSoftware.OASIS.API.Providers.EspressoSystemsOASIS;
using NextGenSoftware.OASIS.API.Providers.FhenixOASIS;
using NextGenSoftware.OASIS.API.Providers.AztecOASIS;
using NextGenSoftware.OASIS.API.Providers.PinataOASIS;
using NextGenSoftware.OASIS.API.Providers.OrbitDBOASIS;
using NextGenSoftware.OASIS.API.Providers.AlchemyOASIS;
using NextGenSoftware.OASIS.API.Providers.CovalentOASIS;
using NextGenSoftware.OASIS.API.Providers.DuneAnalyticsOASIS;
using NextGenSoftware.OASIS.API.Providers.LoomOASIS;
using NextGenSoftware.OASIS.API.Providers.WRLD3DOASIS;
using NextGenSoftware.OASIS.API.Providers.MapboxOASIS;
using NextGenSoftware.OASIS.API.Providers.GoogleMapsOASIS;
using NextGenSoftware.OASIS.API.Providers.HEREMapsOASIS;
using NextGenSoftware.OASIS.API.Providers.DatabricksOASIS;
using NextGenSoftware.OASIS.API.Providers.PrivyOASIS;
using NextGenSoftware.OASIS.API.Providers.GitcoinPassportOASIS;
using NextGenSoftware.OASIS.API.Providers.ConnextOASIS;
using NextGenSoftware.OASIS.API.Providers.OrionProtocolOASIS;
using NextGenSoftware.OASIS.API.Providers.ONION_Protocol;
using NextGenSoftware.OASIS.API.Providers.HoloOASIS;
using NextGenSoftware.OASIS.API.Providers.QuickNodeOASIS;
using NextGenSoftware.OASIS.API.Providers.ReclaimProtocolOASIS;
using NextGenSoftware.OASIS.API.Providers.SelfProtocolOASIS;
using NextGenSoftware.OASIS.API.Providers.zkPassOASIS;
using NextGenSoftware.OASIS.API.Providers.HolonymOASIS;
using NextGenSoftware.OASIS.API.Providers.ScuttlebuttOASIS;
using NextGenSoftware.OASIS.API.Providers.SubqueryOASIS;
using NextGenSoftware.OASIS.API.Providers.TheGraphOASIS;
using NextGenSoftware.OASIS.API.Providers.SEEDSOASIS;
using NextGenSoftware.OASIS.API.Providers.DiscordOASIS;
using NextGenSoftware.OASIS.API.Providers.TelegramOASIS;
using NextGenSoftware.OASIS.API.Providers.FastlyOASIS;
using NextGenSoftware.OASIS.API.Providers.CeramicOASIS;
using NextGenSoftware.OASIS.API.Providers.OracleObjectStorageOASIS;
using NextGenSoftware.OASIS.API.Providers.ThreeFoldOASIS;
using NextGenSoftware.OASIS.API.Providers.CivicOASIS;
using NextGenSoftware.OASIS.API.Providers.LivepeerOASIS;
using NextGenSoftware.OASIS.API.Providers.AlgoliaOASIS;
using NextGenSoftware.OASIS.API.Providers.ENSOASIS;
using NextGenSoftware.OASIS.API.Providers.ChainLinkOASIS;
using NextGenSoftware.OASIS.API.Providers.deBridgeOASIS;
using NextGenSoftware.OASIS.API.Providers.HyperlaneOASIS;
using NextGenSoftware.OASIS.API.Providers.CardanoOASIS;
using NextGenSoftware.OASIS.API.Providers.PolkadotOASIS;
using NextGenSoftware.OASIS.API.Providers.ElrondOASIS;
using NextGenSoftware.OASIS.API.Providers.StarknetOASIS;
using NextGenSoftware.OASIS.API.Providers.TONOASIS;
using NextGenSoftware.OASIS.API.Providers.RadixOASIS;
using NextGenSoftware.OASIS.API.Providers.AlgorandOASIS;
using System;
using System.Collections.Generic;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Providers.MarqoOASIS;
using NextGenSoftware.OASIS.API.Providers.ConvexOASIS;
using NextGenSoftware.OASIS.API.Providers.SuiOASIS;
using NextGenSoftware.OASIS.API.Providers.HashgraphOASIS;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.ActivityPubOASIS;
using NextGenSoftware.OASIS.API.Providers.ArangoDBOASIS;
using NextGenSoftware.OASIS.API.Providers.ArcadeDBOASIS;
using NextGenSoftware.OASIS.API.Providers.ArweaveOASIS;
using NextGenSoftware.OASIS.API.Providers.AWSOASIS;
using NextGenSoftware.OASIS.API.Providers.AWSS3OASIS;
using NextGenSoftware.OASIS.API.Providers.AzureCosmosDBOASIS;
using NextGenSoftware.OASIS.API.Providers.CassandraOASIS;
using NextGenSoftware.OASIS.API.Providers.CockroachDBOASIS;
using NextGenSoftware.OASIS.API.Providers.CosmosBlockChainOASIS;
using NextGenSoftware.OASIS.API.Providers.AzureStorageOASIS;
using NextGenSoftware.OASIS.API.Providers.CouchDBOASIS;
using NextGenSoftware.OASIS.API.Providers.PouchDBOASIS;
using NextGenSoftware.OASIS.API.Providers.DuckDBOASIS;
using NextGenSoftware.OASIS.API.Providers.DynamoDBOASIS;
using NextGenSoftware.OASIS.API.Providers.ElasticsearchOASIS;
using NextGenSoftware.OASIS.API.Providers.FirebaseOASIS;
using NextGenSoftware.OASIS.API.Providers.SupabaseOASIS;
using NextGenSoftware.OASIS.API.Providers.InfluxDBOASIS;
using NextGenSoftware.OASIS.API.Providers.GoogleCloudOASIS;
using NextGenSoftware.OASIS.API.Providers.IPFSOASIS;
using NextGenSoftware.OASIS.API.Providers.MeilisearchOASIS;
using NextGenSoftware.OASIS.API.Providers.MinIOOASIS;
using NextGenSoftware.OASIS.API.Providers.TigrisOASIS;
using NextGenSoftware.OASIS.API.Providers.MilvusOASIS;
using NextGenSoftware.OASIS.API.Providers.ZillizOASIS;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;
using NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;
using NextGenSoftware.OASIS.API.Providers.OpenSearchOASIS;
using NextGenSoftware.OASIS.API.Providers.PlanetScaleOASIS;
using NextGenSoftware.OASIS.API.Providers.PocketBaseOASIS;
using NextGenSoftware.OASIS.API.Providers.PineconeOASIS;
using NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS;
using NextGenSoftware.OASIS.API.Providers.NeonOASIS;
using NextGenSoftware.OASIS.API.Providers.NileOASIS;
using NextGenSoftware.OASIS.API.Providers.FlyIOOASIS;
using NextGenSoftware.OASIS.API.Providers.RedisOASIS;
using NextGenSoftware.OASIS.API.Providers.LitestreamOASIS;
using NextGenSoftware.OASIS.API.Providers.QuestDBOASIS;
using NextGenSoftware.OASIS.API.Providers.BigQueryOASIS;
using NextGenSoftware.OASIS.API.Providers.SnowflakeOASIS;
using NextGenSoftware.OASIS.API.Providers.RedshiftOASIS;
using NextGenSoftware.OASIS.API.Providers.MoralisOASIS;
using NextGenSoftware.OASIS.API.Providers.MoralisStreamsOASIS;
using NextGenSoftware.OASIS.API.Providers.NansenOASIS;
using NextGenSoftware.OASIS.API.Providers.PrivyServerWalletsOASIS;
using NextGenSoftware.OASIS.API.Providers.MotherDuckOASIS;
using NextGenSoftware.OASIS.API.Providers.RavenDBOASIS;
using NextGenSoftware.OASIS.API.Providers.CouchbaseOASIS;
using NextGenSoftware.OASIS.API.Providers.PgVectorOASIS;
using NextGenSoftware.OASIS.API.Providers.VercelKVOASIS;
using NextGenSoftware.OASIS.API.Providers.OracleDBOASIS;
using NextGenSoftware.OASIS.API.Providers.UpstashOASIS;
using NextGenSoftware.OASIS.API.Providers.ValKeyOASIS;
using NextGenSoftware.OASIS.API.Providers.KeyDBOASIS;
using NextGenSoftware.OASIS.API.Providers.DragonflyOASIS;
using NextGenSoftware.OASIS.API.Providers.GarnetOASIS;
using NextGenSoftware.OASIS.API.Providers.ScyllaDBOASIS;
using NextGenSoftware.OASIS.API.Providers.SOLANAOASIS;
using NextGenSoftware.OASIS.API.Providers.SOLIDOASIS;
using NextGenSoftware.OASIS.API.Providers.TursoOASIS;
using NextGenSoftware.OASIS.API.Providers.SolrOASIS;
using NextGenSoftware.OASIS.API.Providers.TypesenseOASIS;
using NextGenSoftware.OASIS.API.Providers.QdrantOASIS;
using NextGenSoftware.OASIS.API.Providers.WeaviateOASIS;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using NextGenSoftware.OASIS.API.Providers.SQLServerDBOASIS;
using NextGenSoftware.OASIS.API.Providers.SurrealDBOASIS;
using NextGenSoftware.OASIS.API.Providers.ChromaOASIS;
using NextGenSoftware.OASIS.API.Providers.ClickHouseOASIS;
using NextGenSoftware.OASIS.API.Providers.LocalFileOASIS;
using NextGenSoftware.OASIS.API.Providers.NATSJetStreamOASIS;
using NextGenSoftware.OASIS.API.Providers.NostrOASIS;
using NextGenSoftware.OASIS.API.Providers.MatrixOASIS;
using NextGenSoftware.OASIS.API.Providers.DenoDeployOASIS;
using NextGenSoftware.OASIS.API.Providers.MemcachedOASIS;
using NextGenSoftware.OASIS.API.Providers.DaprOASIS;
using NextGenSoftware.OASIS.API.Providers.TablelandOASIS;
using NextGenSoftware.OASIS.API.Providers.BitcoinOASIS;
using NextGenSoftware.OASIS.API.Providers.StellarOASIS;
using NextGenSoftware.OASIS.API.Providers.NEAROASIS;
using NextGenSoftware.OASIS.API.Providers.AptosOASIS;
using NextGenSoftware.OASIS.API.Providers.UrbitOASIS;
using NextGenSoftware.OASIS.API.Providers.PinotOASIS;
using NextGenSoftware.OASIS.API.Providers.XRPLOASIS;
using NextGenSoftware.OASIS.API.Providers.TemporalOASIS;
using NextGenSoftware.OASIS.API.Providers.TRONOASIS;
using NextGenSoftware.OASIS.API.Providers.FaunaOASIS;
using NextGenSoftware.OASIS.API.Providers.WakuOASIS;
using NextGenSoftware.OASIS.API.Providers.DruidOASIS;
using NextGenSoftware.OASIS.API.Providers.BlueSkyOASIS;
using NextGenSoftware.OASIS.API.Providers.NetlifyBlobsOASIS;
using NextGenSoftware.OASIS.API.Providers.AppwriteOASIS;
using NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS;
using NextGenSoftware.OASIS.API.Providers.CloudflareD1OASIS;
using NextGenSoftware.OASIS.API.Providers.CloudflareOASIS;
using NextGenSoftware.OASIS.API.Providers.TimescaleDBOASIS;
using NextGenSoftware.OASIS.API.Providers.XataOASIS;

using NextGenSoftware.OASIS.API.Providers.FlowOASIS;
using NextGenSoftware.OASIS.API.Providers.DecentralandOASIS;
using NextGenSoftware.OASIS.API.Providers.EclipseOASIS;

using NextGenSoftware.OASIS.API.Providers.EASOASIS;
using NextGenSoftware.OASIS.API.Providers.PolybaseOASIS;

using NextGenSoftware.OASIS.API.Providers.WormholeOASIS;
using NextGenSoftware.OASIS.API.Providers.BlockscoutOASIS;

using NextGenSoftware.OASIS.API.Providers.GUNOASIS;
using NextGenSoftware.OASIS.API.Providers.FarcasterOASIS;

using NextGenSoftware.OASIS.API.Providers.LayerZeroV2OASIS;

using NextGenSoftware.OASIS.API.Providers.FilecoinOASIS;

using NextGenSoftware.OASIS.API.Providers.SignProtocolOASIS;

using NextGenSoftware.OASIS.API.Providers.BlockStackOASIS;

using NextGenSoftware.OASIS.API.Providers.EOSIOOASIS;





namespace NextGenSoftware.OASIS.OASISBootLoader
{
    /// <summary>
    /// Readers for importing from a caller-supplied connection. They use the shipping provider readers, created
    /// with placeholder settings and never activated: a connection names everything the reader needs, so importing your own
    /// database does not depend on the node having that provider configured or enabled. The placeholders are never contacted.
    /// </summary>
    public static class NativeImportReaders
    {
        /// <summary>The provider types that can import from a caller-supplied connection.</summary>
        public static readonly IReadOnlyList<ProviderType> SupportedTypes = new[]
        {
            ProviderType.MongoDBOASIS, ProviderType.Neo4jOASIS, ProviderType.SQLLiteDBOASIS, ProviderType.AzureCosmosDBOASIS,
            ProviderType.SOLIDOASIS, ProviderType.ActivityPubOASIS, ProviderType.IPFSOASIS, ProviderType.SolanaOASIS,
            ProviderType.DuckDBOASIS, ProviderType.LocalFileOASIS, ProviderType.FlowOASIS, ProviderType.DecentralandOASIS, ProviderType.EclipseOASIS, ProviderType.NATSJetStreamOASIS, ProviderType.NostrOASIS, ProviderType.MatrixOASIS, ProviderType.DenoDeployOASIS, ProviderType.MemcachedOASIS, ProviderType.DaprOASIS, ProviderType.EthereumOASIS, ProviderType.OptimismOASIS, ProviderType.TablelandOASIS, ProviderType.WakuOASIS, ProviderType.DruidOASIS, ProviderType.BaseOASIS, ProviderType.BlueSkyOASIS, ProviderType.BitcoinOASIS, ProviderType.StellarOASIS, ProviderType.NEAROASIS, ProviderType.AptosOASIS, ProviderType.UrbitOASIS, ProviderType.PinotOASIS, ProviderType.XRPLOASIS, ProviderType.TemporalOASIS, ProviderType.TRONOASIS, ProviderType.FaunaOASIS, ProviderType.NetlifyBlobsOASIS, ProviderType.AppwriteOASIS, ProviderType.CloudflareD1OASIS, ProviderType.CloudflareOASIS, ProviderType.ArweaveOASIS, ProviderType.CouchDBOASIS, ProviderType.MeilisearchOASIS,
            ProviderType.SolrOASIS, ProviderType.PostgreSQLOASIS, ProviderType.TimescaleDBOASIS, ProviderType.XataOASIS, ProviderType.RedisOASIS,
            ProviderType.ArangoDBOASIS, ProviderType.ElasticsearchOASIS, ProviderType.OpenSearchOASIS, ProviderType.TypesenseOASIS,
            ProviderType.QdrantOASIS, ProviderType.DynamoDBOASIS, ProviderType.CassandraOASIS, ProviderType.ScyllaDBOASIS,
            ProviderType.FirebaseOASIS, ProviderType.SupabaseOASIS, ProviderType.PlanetScaleOASIS, ProviderType.InfluxDBOASIS,
            ProviderType.PocketBaseOASIS, ProviderType.TursoOASIS, ProviderType.CockroachDBOASIS, ProviderType.MinIOOASIS,
            ProviderType.WeaviateOASIS, ProviderType.SQLServerDBOASIS, ProviderType.ValKeyOASIS, ProviderType.KeyDBOASIS,
            ProviderType.DragonflyOASIS, ProviderType.GarnetOASIS, ProviderType.GoogleCloudOASIS, ProviderType.AzureStorageOASIS,
            ProviderType.NeonOASIS, ProviderType.NileOASIS, ProviderType.FlyIOOASIS, ProviderType.SurrealDBOASIS,
            ProviderType.ChromaOASIS, ProviderType.ClickHouseOASIS, ProviderType.MilvusOASIS, ProviderType.ZillizOASIS,
            ProviderType.AWSS3OASIS, ProviderType.AWSOASIS, ProviderType.PouchDBOASIS, ProviderType.ArcadeDBOASIS,
            ProviderType.TigrisOASIS, ProviderType.UpstashOASIS, ProviderType.PineconeOASIS, ProviderType.PgVectorOASIS,
            ProviderType.VercelKVOASIS, ProviderType.LitestreamOASIS, ProviderType.QuestDBOASIS, ProviderType.BigQueryOASIS, ProviderType.SnowflakeOASIS, ProviderType.RedshiftOASIS, ProviderType.MoralisOASIS, ProviderType.MoralisStreamsOASIS, ProviderType.NansenOASIS, ProviderType.PrivyServerWalletsOASIS, ProviderType.MotherDuckOASIS,
            ProviderType.RavenDBOASIS, ProviderType.OracleDBOASIS, ProviderType.CouchbaseOASIS,
            ProviderType.HashgraphOASIS, ProviderType.SuiOASIS, ProviderType.ScrollOASIS, ProviderType.MonadOASIS, ProviderType.RoninOASIS, ProviderType.ArbitrumOASIS, ProviderType.AvalancheOASIS, ProviderType.FantomOASIS, ProviderType.BNBChainOASIS, ProviderType.BasechainOASIS, ProviderType.MarqoOASIS, ProviderType.ConvexOASIS, ProviderType.CosmosBlockChainOASIS, ProviderType.CelestiaOASIS, ProviderType.AkashOASIS, ProviderType.AxelarOASIS, ProviderType.deBridgeOASIS, ProviderType.HyperlaneOASIS, ProviderType.ChainLinkOASIS, ProviderType.ENSOASIS, ProviderType.LensOASIS, ProviderType.LensV2OASIS, ProviderType.SynapseOASIS, ProviderType.GoldskyOASIS, ProviderType.ProofOfHumanityOASIS, ProviderType.PushProtocolOASIS, ProviderType.ENSOffchainOASIS, ProviderType.WorldIDOASIS, ProviderType.SuiZkLoginOASIS, ProviderType.PolygonIDOASIS, ProviderType.TheSandboxOASIS, ProviderType.ChainlinkFunctionsOASIS, ProviderType.BiconomyOASIS, ProviderType.CloudinaryOASIS, ProviderType.LitProtocolOASIS, ProviderType.PimlicoOASIS, ProviderType.ZeroDevOASIS, ProviderType.XMTPOASIS, ProviderType.ReservoirOASIS, ProviderType.MidenOASIS, ProviderType.EspressoSystemsOASIS, ProviderType.FhenixOASIS, ProviderType.CivicOASIS, ProviderType.LivepeerOASIS, ProviderType.PinataOASIS, ProviderType.OrbitDBOASIS, ProviderType.AlchemyOASIS, ProviderType.CovalentOASIS, ProviderType.DuneAnalyticsOASIS, ProviderType.LoomOASIS, ProviderType.WRLD3DOASIS, ProviderType.MapboxOASIS, ProviderType.GoogleMapsOASIS, ProviderType.HEREMapsOASIS, ProviderType.DatabricksOASIS, ProviderType.PrivyOASIS, ProviderType.InfuraOASIS, ProviderType.GitcoinPassportOASIS, ProviderType.ConnextOASIS, ProviderType.OrionProtocolOASIS, ProviderType.OnionOASIS, ProviderType.HoloOASIS, ProviderType.GelatoNetworkOASIS, ProviderType.TenderlyOASIS, ProviderType.RitualOASIS, ProviderType.AnkrOASIS, ProviderType.ZkSyncSSOOASIS, ProviderType.QuickNodeOASIS, ProviderType.ReclaimProtocolOASIS, ProviderType.SelfProtocolOASIS, ProviderType.zkPassOASIS, ProviderType.HolonymOASIS, ProviderType.ScuttlebuttOASIS, ProviderType.SubqueryOASIS, ProviderType.TheGraphOASIS, ProviderType.SEEDSOASIS, ProviderType.DiscordOASIS, ProviderType.TelegramOASIS, ProviderType.FastlyOASIS, ProviderType.CeramicOASIS, ProviderType.OracleObjectStorageOASIS, ProviderType.ThreeFoldOASIS, ProviderType.AztecOASIS, ProviderType.SafeOASIS, ProviderType.CargoOASIS, ProviderType.AlgoliaOASIS, ProviderType.EigenLayerOASIS, ProviderType.LayerZeroOASIS, ProviderType.EOSIOOASIS, ProviderType.TelosOASIS, ProviderType.BlockStackOASIS, ProviderType.ChainflipOASIS, ProviderType.SignProtocolOASIS, ProviderType.FilecoinOASIS, ProviderType.LayerZeroV2OASIS, ProviderType.StargateOASIS, ProviderType.GUNOASIS, ProviderType.FarcasterOASIS, ProviderType.BlockscoutOASIS, ProviderType.WormholeOASIS, ProviderType.PolybaseOASIS, ProviderType.EASOASIS, ProviderType.LineaOASIS, ProviderType.PolygonOASIS,
            ProviderType.AbstractOASIS, ProviderType.BerachainOASIS, ProviderType.SeiOASIS, ProviderType.ZkSyncOASIS, ProviderType.ImmutableZkEVMOASIS, ProviderType.TONOASIS, ProviderType.RadixOASIS, ProviderType.AlgorandOASIS,
            ProviderType.StarknetOASIS, ProviderType.PolkadotOASIS, ProviderType.BittensorOASIS, ProviderType.CardanoOASIS, ProviderType.StoryProtocolOASIS, ProviderType.RootstockOASIS, ProviderType.ElrondOASIS, ProviderType.ZcashOASIS
        };

        /// <summary>A reader for the type, or null when that provider cannot import native data.</summary>
        public static INativeDataImportProvider Create(ProviderType providerType) => providerType switch
        {
            ProviderType.MongoDBOASIS => new MongoDBOASIS("mongodb://127.0.0.1:27017", "oasis-native-reader"),
            ProviderType.Neo4jOASIS => new Neo4jOASIS("bolt://127.0.0.1:7687", "reader", "reader"),
            ProviderType.SQLLiteDBOASIS => new SQLLiteDBOASIS("Data Source=:memory:"),
            ProviderType.AzureCosmosDBOASIS => new AzureCosmosDBOASIS(new Uri("https://127.0.0.1:8081"), "unused", "unused", new List<string>()),
            ProviderType.SOLIDOASIS => new SOLIDOASIS("https://reader.invalid", ""),
            ProviderType.ActivityPubOASIS => new ActivityPubNativeSelectionReader(),
            ProviderType.IPFSOASIS => new IPFSOASIS(OASISDNAManager.OASISDNA ?? new OASISDNA()),
            ProviderType.SolanaOASIS => CreateSolana(),
            ProviderType.EclipseOASIS => new EclipseNativeTransactionReader(),
            ProviderType.DecentralandOASIS => new CatalystSceneNativeReader(),
            ProviderType.FlowOASIS => new FlowNativeEventReader(),
            ProviderType.EASOASIS => new EasNativeAttestationReader(),
            ProviderType.PolybaseOASIS => new PolybaseNativeDataReader(),
            ProviderType.BlockscoutOASIS => new BlockscoutNativeTransactionReader(),
            ProviderType.WormholeOASIS => new WormholeNativeVaaReader(),
            ProviderType.FarcasterOASIS => new SnapchainNativeCastReader(),
            ProviderType.GUNOASIS => new GunNativeGraphReader(),
            ProviderType.StargateOASIS => new LayerZeroNativeMessageReader(ProviderType.StargateOASIS),
            ProviderType.LayerZeroV2OASIS => new LayerZeroNativeMessageReader(),
            ProviderType.FilecoinOASIS => new LotusNativeMessageReader(),
            ProviderType.SignProtocolOASIS => new SignScanNativeAttestationReader(),
            ProviderType.BlockStackOASIS => new StacksNativeTransactionReader(),
            ProviderType.ChainflipOASIS => new SubstrateNativeExtrinsicReader(ProviderType.ChainflipOASIS),
            ProviderType.EOSIOOASIS => new AntelopeNativeBlockReader(ProviderType.EOSIOOASIS),
            ProviderType.TelosOASIS => new AntelopeNativeBlockReader(ProviderType.TelosOASIS),
            ProviderType.LayerZeroOASIS => new LayerZeroNativeMessageReader(ProviderType.LayerZeroOASIS),
            ProviderType.EigenLayerOASIS => new EvmNativeLogReader(ProviderType.EigenLayerOASIS),
            ProviderType.LocalFileOASIS => new LocalFileOASIS(),
            ProviderType.NATSJetStreamOASIS => new NATSJetStreamOASIS(),
            ProviderType.NostrOASIS => new NostrOASIS(),
            ProviderType.DenoDeployOASIS => new DenoDeployOASIS("unused", "reader"),
            ProviderType.MemcachedOASIS => new MemcachedNativeDataReader(),
            ProviderType.DaprOASIS => new DaprNativeDataReader(),
            ProviderType.EthereumOASIS => new EvmNativeLogReader(ProviderType.EthereumOASIS),
            ProviderType.OptimismOASIS => new EvmNativeLogReader(ProviderType.OptimismOASIS),
            ProviderType.TablelandOASIS => new TablelandNativeDataReader(),
            ProviderType.BitcoinOASIS => new BitcoinNativeDataReader(),
            ProviderType.StellarOASIS => new StellarNativeDataReader(),
            ProviderType.NEAROASIS => new NearNativeDataReader(),
            ProviderType.AptosOASIS => new AptosNativeDataReader(),
            ProviderType.UrbitOASIS => new UrbitNativeDataReader(),
            ProviderType.PinotOASIS => new PinotNativeDataReader(),
            ProviderType.XRPLOASIS => new XrplNativeDataReader(),
            ProviderType.TemporalOASIS => new TemporalNativeDataReader(),
            ProviderType.TRONOASIS => new TronNativeDataReader(),
            ProviderType.FaunaOASIS => new FaunaNativeDataReader(),
            ProviderType.WakuOASIS => new WakuNativeDataReader(),
            ProviderType.DruidOASIS => new DruidNativeDataReader(),
            ProviderType.HashgraphOASIS => new HederaNativeDataReader(),
            ProviderType.SuiOASIS => new SuiNativeDataReader(),
            ProviderType.ScrollOASIS => new EvmNativeLogReader(ProviderType.ScrollOASIS),
            ProviderType.MonadOASIS => new EvmNativeLogReader(ProviderType.MonadOASIS),
            ProviderType.RoninOASIS => new EvmNativeLogReader(ProviderType.RoninOASIS),
            ProviderType.ArbitrumOASIS => new EvmNativeLogReader(ProviderType.ArbitrumOASIS),
            ProviderType.AvalancheOASIS => new EvmNativeLogReader(ProviderType.AvalancheOASIS),
            ProviderType.FantomOASIS => new EvmNativeLogReader(ProviderType.FantomOASIS),
            ProviderType.BNBChainOASIS => new EvmNativeLogReader(ProviderType.BNBChainOASIS),
            ProviderType.BasechainOASIS => new EvmNativeLogReader(ProviderType.BasechainOASIS),
            ProviderType.MarqoOASIS => new MarqoNativeDataReader(),
            ProviderType.ConvexOASIS => new ConvexNativeDataReader(),
            ProviderType.CosmosBlockChainOASIS => new CometBftNativeTransactionReader(ProviderType.CosmosBlockChainOASIS),
            ProviderType.CelestiaOASIS => new CometBftNativeTransactionReader(ProviderType.CelestiaOASIS),
            ProviderType.HyperlaneOASIS => new HyperlaneNativeMessageReader(),
            ProviderType.deBridgeOASIS => new DeBridgeNativeOrderReader(),
            ProviderType.ChainLinkOASIS => new ChainLinkNativeRoundReader(),
            ProviderType.ENSOASIS => new EnsNativeRegistryReader(),
            ProviderType.SynapseOASIS => new SynapseNativeRfqReader(),
            ProviderType.GoldskyOASIS => new GoldskyNativeEntityReader(),
            ProviderType.ProofOfHumanityOASIS => new ProofOfHumanityNativeRegistryReader(),
            ProviderType.PushProtocolOASIS => new PushProtocolNativeChannelReader(),
            ProviderType.CivicOASIS => new CivicNativeGatewayNetworkReader(),
            ProviderType.LivepeerOASIS => new LivepeerNativeOrchestratorReader(),
            ProviderType.PinataOASIS => new PinataNativeBlockReader(),
            ProviderType.OrbitDBOASIS => new OrbitDbNativeKeyValueReader(),
            ProviderType.MapboxOASIS => new MapboxNativeStyleReader(),
            ProviderType.GoogleMapsOASIS => new GoogleMapsNativeStyleReader(),
            ProviderType.HEREMapsOASIS => new HereNativeStyleReader(),
            ProviderType.DatabricksOASIS => new DatabricksNativeNotebookReader(),
            ProviderType.PrivyOASIS => new PrivyNativeJwksReader(),
            ProviderType.InfuraOASIS => new InfuraNativeBlockReader(),
            ProviderType.WRLD3DOASIS => new WrldNativeFloorReader(),
            ProviderType.LoomOASIS => new LoomNativeVideoReader(),
            ProviderType.DuneAnalyticsOASIS => new DuneNativeExecutionReader(),
            ProviderType.CovalentOASIS => new GoldRushNativeTransactionReader(),
            ProviderType.AlchemyOASIS => new AlchemyNativeNftReader(),
            ProviderType.GitcoinPassportOASIS => new HumanPassportNativeScoreReader(),
            ProviderType.ConnextOASIS => new ConnextNativeOriginEventReader(),
            ProviderType.OrionProtocolOASIS => new OrionNativeTradeReader(),
            ProviderType.OnionOASIS => new OnionNativeKeyValueReader(),
            ProviderType.HoloOASIS => new HolochainNativeHolonReader(),
            ProviderType.GelatoNetworkOASIS or ProviderType.TenderlyOASIS or ProviderType.RitualOASIS or ProviderType.AnkrOASIS => new EvmNativeBlockMetadataReader(providerType),
            ProviderType.ZkSyncSSOOASIS => new ZkSyncSsoNativeValidatorReader(),
            ProviderType.QuickNodeOASIS => new QuickNodeNativeSolanaReader(),
            ProviderType.ReclaimProtocolOASIS => new ReclaimNativeVerifierReader(),
            ProviderType.SelfProtocolOASIS => new SelfNativeRegistryReader(),
            ProviderType.zkPassOASIS => new ZkPassNativeAttestationReader(),
            ProviderType.HolonymOASIS => new HolonymNativeAttestationReader(),
            ProviderType.ScuttlebuttOASIS => new ScuttlebuttNativeFeedReader(),
            ProviderType.SubqueryOASIS => new SubqueryNativeDictionaryReader(),
            ProviderType.TheGraphOASIS => new TheGraphNativeStudioStatusReader(),
            ProviderType.SEEDSOASIS => new SeedsNativeSettingsReader(),
            ProviderType.DiscordOASIS => new DiscordNativeGuildReader(),
            ProviderType.TelegramOASIS => new TelegramNativePublicPostReader(),
            ProviderType.FastlyOASIS => new FastlyNativeComputeKvReader(),
            ProviderType.CeramicOASIS => new CeramicNativeStreamReader(),
            ProviderType.OracleObjectStorageOASIS => new OracleObjectStorageNativeMetadataReader(),
            ProviderType.ThreeFoldOASIS => new ThreeFoldNativeNodeReader(),
            ProviderType.AztecOASIS => new AztecNativeBlockReader(),
            ProviderType.FhenixOASIS => new FhenixNativeTaskManagerReader(),
            ProviderType.EspressoSystemsOASIS => new EspressoNativeBlockHeaderReader(),
            ProviderType.MidenOASIS => new MidenNativeBlockHeaderReader(),
            ProviderType.ReservoirOASIS => new ReservoirNativeTokenReader(),
            ProviderType.XMTPOASIS => new XmtpNativeInboxReader(),
            ProviderType.ZeroDevOASIS => new ZeroDevKernelNativeContractReader(),
            ProviderType.PimlicoOASIS => new PimlicoNativeEntryPointReader(),
            ProviderType.LitProtocolOASIS => new LitChipotleNativeContractReader(),
            ProviderType.CloudinaryOASIS => new CloudinaryNativeImageReader(),
            ProviderType.BiconomyOASIS => new BiconomyNativeChainReader(),
            ProviderType.ChainlinkFunctionsOASIS => new ChainlinkFunctionsNativeSubscriptionReader(),
            ProviderType.TheSandboxOASIS => new SandboxNativeContractReader(),
            ProviderType.PolygonIDOASIS => new PolygonIdNativeSchemaReader(),
            ProviderType.SuiZkLoginOASIS => new SuiZkLoginNativeIssuerReader(),
            ProviderType.WorldIDOASIS => new WorldIdNativeComponentReader(),
            ProviderType.ENSOffchainOASIS => new ENSOffchainNativeNameReader(),
            ProviderType.AlgoliaOASIS => new AlgoliaNativeDataReader(),
            ProviderType.AxelarOASIS => new CometBftNativeTransactionReader(ProviderType.AxelarOASIS),
            ProviderType.CargoOASIS => new EvmNativeLogReader(ProviderType.CargoOASIS),
            ProviderType.SafeOASIS => new EvmNativeLogReader(ProviderType.SafeOASIS),
            ProviderType.LensOASIS => new EvmNativeLogReader(ProviderType.LensOASIS),
            ProviderType.LensV2OASIS => new EvmNativeLogReader(ProviderType.LensV2OASIS),
            ProviderType.AkashOASIS => new CometBftNativeTransactionReader(ProviderType.AkashOASIS),
            ProviderType.AbstractOASIS => new EvmNativeLogReader(ProviderType.AbstractOASIS),
            ProviderType.BerachainOASIS => new EvmNativeLogReader(ProviderType.BerachainOASIS),
            ProviderType.SeiOASIS => new EvmNativeLogReader(ProviderType.SeiOASIS),
            ProviderType.ZkSyncOASIS => new EvmNativeLogReader(ProviderType.ZkSyncOASIS),
            ProviderType.ImmutableZkEVMOASIS => new EvmNativeLogReader(ProviderType.ImmutableZkEVMOASIS),
            ProviderType.AlgorandOASIS => new AlgorandNativeTransactionReader(),
            ProviderType.RadixOASIS => new RadixNativeTransactionReader(),
            ProviderType.TONOASIS => new TonNativeTransactionReader(),
            ProviderType.PolkadotOASIS => new SubstrateNativeExtrinsicReader(ProviderType.PolkadotOASIS),
            ProviderType.BittensorOASIS => new SubstrateNativeExtrinsicReader(ProviderType.BittensorOASIS),
            ProviderType.StoryProtocolOASIS => new EvmNativeLogReader(ProviderType.StoryProtocolOASIS),
            ProviderType.RootstockOASIS => new EvmNativeLogReader(ProviderType.RootstockOASIS),
            ProviderType.CardanoOASIS => new CardanoNativeTransactionReader(),
            ProviderType.StarknetOASIS => new StarknetNativeReceiptReader(),
            ProviderType.ElrondOASIS => new MultiversXNativeTransactionReader(),
            ProviderType.ZcashOASIS => new BitcoinNativeDataReader(ProviderType.ZcashOASIS),
            ProviderType.LineaOASIS => new EvmNativeLogReader(ProviderType.LineaOASIS),
            ProviderType.PolygonOASIS => new EvmNativeLogReader(ProviderType.PolygonOASIS),
            ProviderType.BaseOASIS => new EvmNativeLogReader(ProviderType.BaseOASIS),
            ProviderType.BlueSkyOASIS => new BlueSkyNativeDataReader(),
            ProviderType.NetlifyBlobsOASIS => new NetlifyBlobsNativeDataReader(),
            ProviderType.AppwriteOASIS => new AppwriteNativeDataReader(),
            ProviderType.MatrixOASIS => new MatrixOASIS("https://reader.invalid", "unused", "!reader:reader.invalid", new byte[32]),
            ProviderType.CloudflareD1OASIS => new CloudflareD1OASIS("unused", "unused", "unused"),
            ProviderType.CloudflareOASIS => new CloudflareNativeDataReader(),
            ProviderType.DuckDBOASIS => new DuckDBOASIS("Data Source=:memory:"),
            ProviderType.ArweaveOASIS => new ArweaveOASIS(),
            ProviderType.CouchDBOASIS => new CouchDBOASIS(),
            ProviderType.MeilisearchOASIS => new MeilisearchOASIS("http://reader.invalid"),
            ProviderType.SolrOASIS => new SolrOASIS(),
            ProviderType.TypesenseOASIS => new TypesenseOASIS("http://reader.invalid", "unused"),
            ProviderType.QdrantOASIS => new QdrantOASIS("http://reader.invalid"),
            ProviderType.WeaviateOASIS => new WeaviateOASIS("http://reader.invalid"),
            ProviderType.SQLServerDBOASIS => new SQLServerDBOASIS("Server=reader.invalid"),
            ProviderType.SurrealDBOASIS => new SurrealDBOASIS("http://reader.invalid", "unused", "unused"),
            ProviderType.ChromaOASIS => new ChromaOASIS("http://reader.invalid"),
            ProviderType.ClickHouseOASIS => new ClickHouseOASIS("Host=reader.invalid"),
            ProviderType.PostgreSQLOASIS => new PostgreSQLOASIS("Host=reader.invalid"),
            ProviderType.XataOASIS => new XataCoreNativeDataReader(),
            ProviderType.TimescaleDBOASIS => new TimescaleDBOASIS("Host=reader.invalid"),
            ProviderType.RedisOASIS => new RedisOASIS("reader.invalid:6379"),
            ProviderType.ArangoDBOASIS => new ArangoDBOASIS(),
            ProviderType.ElasticsearchOASIS => new ElasticsearchOASIS("https://reader.invalid"),
            ProviderType.OpenSearchOASIS => new OpenSearchOASIS("https://reader.invalid"),
            ProviderType.DynamoDBOASIS => new DynamoDBOASIS("reader", "reader", "us-east-1"),
            ProviderType.CassandraOASIS => new CassandraOASIS(new[] { "reader.invalid" }),
            ProviderType.ScyllaDBOASIS => new ScyllaDBOASIS("reader.invalid"),
            ProviderType.FirebaseOASIS => new FirebaseOASIS("https://reader.invalid"),
            ProviderType.SupabaseOASIS => new SupabaseOASIS("https://reader.invalid", "unused"),
            ProviderType.PlanetScaleOASIS => new PlanetScaleOASIS("Server=reader.invalid"),
            ProviderType.InfluxDBOASIS => new InfluxDBOASIS("http://reader.invalid", "unused", "unused", "unused"),
            ProviderType.PocketBaseOASIS => new PocketBaseOASIS("http://reader.invalid", "unused", "unused"),
            ProviderType.TursoOASIS => new TursoOASIS("http://reader.invalid", "unused"),
            ProviderType.CockroachDBOASIS => new CockroachDBOASIS("Host=reader.invalid"),
            ProviderType.MinIOOASIS => new MinIOOASIS("http://reader.invalid:9000", "unused", "unused"),
            ProviderType.ValKeyOASIS => new ValKeyOASIS("reader.invalid:6379"),
            ProviderType.KeyDBOASIS => new KeyDBOASIS("reader.invalid:6379"),
            ProviderType.DragonflyOASIS => new DragonflyOASIS("reader.invalid:6379"),
            ProviderType.GarnetOASIS => new GarnetOASIS("reader.invalid:6379"),
            ProviderType.GoogleCloudOASIS => new GoogleCloudOASIS("reader", "reader", enableStorage: false, enableFirestore: false, enableBigQuery: false),
            ProviderType.AzureStorageOASIS => new AzureStorageOASIS("UseDevelopmentStorage=true"),
            ProviderType.NeonOASIS => new NeonOASIS("Host=reader.invalid"),
            ProviderType.NileOASIS => new NileOASIS("Host=reader.invalid"),
            ProviderType.FlyIOOASIS => new FlyIOOASIS("Host=reader.invalid"),
            ProviderType.MilvusOASIS => new MilvusOASIS("http://reader.invalid:19530"),
            ProviderType.ZillizOASIS => new ZillizOASIS("https://reader.invalid", "unused"),
            ProviderType.AWSS3OASIS => new AWSS3OASIS(new Amazon.S3.AmazonS3Client(new Amazon.Runtime.AnonymousAWSCredentials(),
                new Amazon.S3.AmazonS3Config { RegionEndpoint = Amazon.RegionEndpoint.USEast1, MaxErrorRetry = 0 }), "reader", () => new byte[32]),
            ProviderType.AWSOASIS => new AWSOASIS("us-east-1", "reader", "reader"),
            ProviderType.PouchDBOASIS => new PouchDBOASIS("https://reader.invalid"),
            ProviderType.ArcadeDBOASIS => new ArcadeDBOASIS("http://reader.invalid:2480"),
            ProviderType.TigrisOASIS => new TigrisOASIS("reader", "reader"),
            ProviderType.UpstashOASIS => new UpstashOASIS("https://reader.invalid", "unused"),
            ProviderType.PineconeOASIS => new PineconeOASIS("https://reader.invalid", "unused"),
            ProviderType.RavenDBOASIS => new RavenDBOASIS(new[] { "http://reader.invalid:8080" }, "reader"),
            ProviderType.PgVectorOASIS => new PgVectorOASIS("Host=reader.invalid"),
            ProviderType.VercelKVOASIS => new VercelKVOASIS("https://reader.invalid", "unused"),
            ProviderType.LitestreamOASIS => new LitestreamOASIS(":memory:"),
            ProviderType.QuestDBOASIS => new QuestDBOASIS(),
            ProviderType.BigQueryOASIS => new BigQueryOASIS("reader"),
            ProviderType.SnowflakeOASIS => new SnowflakeNativeTableReader(),
            ProviderType.RedshiftOASIS => new RedshiftCopyFileReader(),
            ProviderType.MoralisOASIS => new MoralisNativeTransactionReader(),
            ProviderType.MoralisStreamsOASIS => new MoralisNativeStreamReader(),
            ProviderType.NansenOASIS => new NansenNativeHistoricalBalanceReader(),
            ProviderType.PrivyServerWalletsOASIS => new PrivyNativeWalletMetadataReader(),
            ProviderType.MotherDuckOASIS => new MotherDuckNativeTableReader(),
            ProviderType.OracleDBOASIS => new OracleDBOASIS("User Id=reader;Password=unused;Data Source=reader.invalid/none"),
            ProviderType.CouchbaseOASIS => new CouchbaseOASIS("couchbase://reader.invalid", "unused", "unused", "reader"),
            _ => null
        };

        private static INativeDataImportProvider CreateSolana()
        {
            var account = new Solnet.Wallet.Account();
            return new SolanaOASIS("https://reader.invalid", account.PrivateKey.Key, account.PublicKey.Key);
        }
    }
}
