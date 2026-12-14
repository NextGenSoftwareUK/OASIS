using System;
using System.Linq;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.OASISBootLoader;
using Xunit;

namespace NextGenSoftware.OASIS.OASISBootLoader.UnitTests
{
    /// <summary>The stateless readers WEB4 uses for a caller-supplied connection exist for every supported type and never touch the network on their own.</summary>
    public class NativeImportReadersTests
    {
        [Fact]
        public void EverySupportedTypeCreatesAReaderOfThatType()
        {
            var supported = NativeImportReaders.SupportedTypes;
            Assert.Equal(222, supported.Count);
            Assert.Equal(supported.Count, supported.Distinct().Count());
            foreach (var type in Enum.GetValues<ProviderType>().Distinct())
            {
                var reader = NativeImportReaders.Create(type);
                if (!supported.Contains(type))
                {
                    Assert.Null(reader);
                    continue;
                }
                Assert.True(reader is not null, $"No native reader is registered for {type}.");
                Assert.Equal(type, reader.NativeDataProviderType);
            }
        }

        [Fact]
        public async Task ActivityPubReaderValidatesThePublicOriginAndExactStatusSelection()
        {
            var reader = Assert.IsAssignableFrom<INativeDataQueryProvider>(
                NativeImportReaders.Create(ProviderType.ActivityPubOASIS));
            using var lifetime = Assert.IsAssignableFrom<IDisposable>(reader);
            var connection = new NativeConnection
            {
                ["instanceUrl"] = "https://mastodon.example/",
                ["publicStatusIds"] = "200,100"
            };

            Assert.Equal("https://mastodon.example/", reader.DescribeNativeConnection(connection));
            Assert.Equal("https://mastodon.example/", reader.DescribeVirtualQueryConnection(connection));

            var wrongSource = await reader.ReadNativeRecordsAsync("unrelated", null!, 1, connection);
            Assert.Equal("NATIVE_IMPORT_READ_FAILED", wrongSource.ErrorCode);
            var foreignCursor = await reader.ReadNativeRecordsAsync("mastodon-public-statuses", "foreign", 1, connection);
            Assert.Equal("NATIVE_IMPORT_READ_FAILED", foreignCursor.ErrorCode);

            connection["publicStatusIds"] = "100,100";
            Assert.Throws<NativeConnectionRefusedException>(() => reader.DescribeNativeConnection(connection));
            connection["publicStatusIds"] = "100";
            connection["instanceUrl"] = "https://mastodon.example/api/";
            Assert.Throws<NativeConnectionRefusedException>(() => reader.DescribeNativeConnection(connection));
        }

        [Fact]
        public async Task MongoReaderDescribesTheApplicationDatabaseAndRejectsSystemSources()
        {
            var reader = NativeImportReaders.Create(ProviderType.MongoDBOASIS)!;
            var fakeUserInfo = new UriBuilder { UserName = "reader", Password = "fixture-password" }.Uri.UserInfo;
            var connection = new NativeConnection
            {
                ["uri"] = $"mongodb://{fakeUserInfo}@beta.example:27018,alpha.example:27017/source"
            };

            Assert.Equal("mongodb://alpha.example:27017,beta.example:27018/source",
                reader.DescribeNativeConnection(connection));
            connection["database"] = "other";
            Assert.Equal("mongodb://alpha.example:27017,beta.example:27018/other",
                reader.DescribeNativeConnection(connection));

            var systemCollection = await reader.ReadNativeRecordsAsync("system.profile", null!, 1, connection);
            Assert.Equal("NATIVE_IMPORT_UNAVAILABLE", systemCollection.ErrorCode);
            var invalidPage = await reader.ReadNativeRecordsAsync("records", null!, 0, connection);
            Assert.Equal("NATIVE_IMPORT_UNAVAILABLE", invalidPage.ErrorCode);

            connection["database"] = "admin";
            Assert.Throws<NativeConnectionRefusedException>(() => reader.DescribeNativeConnection(connection));
        }

        [Fact]
        public async Task PublicAzureBlobReaderValidatesTheAccountAndContainerBeforeReading()
        {
            var reader = NativeImportReaders.Create(ProviderType.AzureStorageOASIS)!;
            var connection = new NativeConnection
            {
                ["publicAccount"] = "azureopendatastorage",
                ["publicContainer"] = "nyctlc",
                ["publicBlobNames"] = """["yellow/part.parquet"]"""
            };

            Assert.Equal("azureblob://azureopendatastorage.blob.core.windows.net/nyctlc",
                reader.DescribeNativeConnection(connection));
            var wrongSource = await reader.ReadNativeRecordsAsync("another-container", null!, 1, connection);
            Assert.True(wrongSource.IsError);

            connection["publicBlobNames"] = """["yellow/part.parquet","yellow/part.parquet"]""";
            Assert.Throws<NativeConnectionRefusedException>(() => reader.DescribeNativeConnection(connection));
        }

        [Fact]
        public async Task PublicTigrisReaderValidatesTheBucketBeforeReading()
        {
            var reader = NativeImportReaders.Create(ProviderType.TigrisOASIS)!;
            var connection = new NativeConnection
            {
                ["publicBucket"] = "helios",
                ["publicObjectKeys"] = """["helios.zarr/.zgroup"]"""
            };

            Assert.Equal("s3://helios.t3.tigrisfiles.io", reader.DescribeNativeConnection(connection));
            var wrongSource = await reader.ReadNativeRecordsAsync("another-bucket", null!, 1, connection);
            Assert.True(wrongSource.IsError);

            connection["publicBucket"] = "helios.example";
            Assert.Throws<NativeConnectionRefusedException>(() => reader.DescribeNativeConnection(connection));
        }

        [Fact]
        public void RegisteredVirtualSourcesExposeTheirQualifiedNativeReaderContracts()
        {
            Assert.IsAssignableFrom<INativeDataProjectionQueryProvider>(
                NativeImportReaders.Create(ProviderType.AzureCosmosDBOASIS));
            foreach (var type in new[] { ProviderType.CloudflareOASIS, ProviderType.DaprOASIS, ProviderType.EthereumOASIS, ProviderType.MemcachedOASIS, ProviderType.AppwriteOASIS, ProviderType.NetlifyBlobsOASIS, ProviderType.BlueSkyOASIS, ProviderType.BaseOASIS, ProviderType.DruidOASIS, ProviderType.WakuOASIS, ProviderType.TablelandOASIS, ProviderType.BitcoinOASIS, ProviderType.StellarOASIS, ProviderType.NEAROASIS, ProviderType.AptosOASIS, ProviderType.UrbitOASIS, ProviderType.PinotOASIS, ProviderType.XRPLOASIS, ProviderType.TemporalOASIS, ProviderType.TRONOASIS, ProviderType.FaunaOASIS, ProviderType.OptimismOASIS, ProviderType.ScrollOASIS, ProviderType.LineaOASIS, ProviderType.PolygonOASIS, ProviderType.SuiOASIS, ProviderType.HashgraphOASIS, ProviderType.StarknetOASIS, ProviderType.PolkadotOASIS, ProviderType.BittensorOASIS, ProviderType.CardanoOASIS, ProviderType.StoryProtocolOASIS, ProviderType.RootstockOASIS, ProviderType.ElrondOASIS, ProviderType.ZcashOASIS, ProviderType.AbstractOASIS, ProviderType.BerachainOASIS, ProviderType.SeiOASIS, ProviderType.ZkSyncOASIS, ProviderType.ImmutableZkEVMOASIS, ProviderType.TONOASIS, ProviderType.RadixOASIS, ProviderType.AlgorandOASIS, ProviderType.CosmosBlockChainOASIS, ProviderType.CelestiaOASIS, ProviderType.XataOASIS, ProviderType.BNBChainOASIS, ProviderType.BasechainOASIS, ProviderType.FantomOASIS, ProviderType.MarqoOASIS, ProviderType.ConvexOASIS, ProviderType.ArbitrumOASIS, ProviderType.AvalancheOASIS, ProviderType.MonadOASIS, ProviderType.RoninOASIS })
                Assert.IsAssignableFrom<INativeDataQueryProvider>(NativeImportReaders.Create(type));
            foreach (var type in new[] { ProviderType.SnowflakeOASIS, ProviderType.RedshiftOASIS, ProviderType.MoralisOASIS, ProviderType.MoralisStreamsOASIS, ProviderType.NansenOASIS, ProviderType.PrivyServerWalletsOASIS, ProviderType.MotherDuckOASIS })
                Assert.IsAssignableFrom<INativeDataQueryProvider>(NativeImportReaders.Create(type));
            foreach (var type in new[] { ProviderType.PostgreSQLOASIS, ProviderType.TimescaleDBOASIS, ProviderType.DuckDBOASIS })
            {
                var reader = NativeImportReaders.Create(type);
                Assert.IsAssignableFrom<INativeDataSchemaProvider>(reader);
                Assert.IsAssignableFrom<INativeDataProjectionQueryProvider>(reader);
                Assert.IsAssignableFrom<INativeDataSnapshotQueryProvider>(reader);
            }
        }

        [Fact]
        public void UnsupportedTypesGetNoReader()
        {
            Assert.Null(NativeImportReaders.Create((ProviderType)int.MaxValue));
            Assert.Null(NativeImportReaders.Create(ProviderType.None));
        }

        [Fact]
        public async Task EveryReaderRefusesAnInternalAddressItWasHandedWithoutConnecting()
        {
            var connections = new (ProviderType, NativeConnection)[]
            {
                (ProviderType.MongoDBOASIS, new NativeConnection { ["uri"] = "mongodb://localhost", ["database"] = "d" }),
                (ProviderType.Neo4jOASIS, new NativeConnection { ["uri"] = "bolt://10.0.0.5", ["username"] = "u", ["password"] = "p" }),
                (ProviderType.PostgreSQLOASIS, new NativeConnection { ["host"] = "localhost", ["database"] = "d", ["username"] = "u", ["password"] = "p" }),
                (ProviderType.TimescaleDBOASIS, new NativeConnection { ["host"] = "10.0.0.5", ["database"] = "d", ["username"] = "u", ["password"] = "p" }),
                (ProviderType.RedisOASIS, new NativeConnection { ["host"] = "localhost", ["patterns"] = "a:*" }),
                (ProviderType.ArangoDBOASIS, new NativeConnection { ["url"] = "https://localhost/", ["database"] = "d", ["username"] = "u", ["password"] = "p" }),
                (ProviderType.ElasticsearchOASIS, new NativeConnection { ["url"] = "https://localhost/" }),
                (ProviderType.OpenSearchOASIS, new NativeConnection { ["url"] = "https://localhost/" }),
                (ProviderType.DynamoDBOASIS, new NativeConnection { ["region"] = "us-east-1", ["accountId"] = "000000000000", ["accessKeyId"] = "k", ["secretAccessKey"] = "s", ["endpoint"] = "https://localhost/" }),
                (ProviderType.CassandraOASIS, new NativeConnection { ["host"] = "localhost", ["keyspace"] = "app" }),
                (ProviderType.ScyllaDBOASIS, new NativeConnection { ["host"] = "10.0.0.5", ["keyspace"] = "app" }),
                (ProviderType.FirebaseOASIS, new NativeConnection { ["url"] = "https://localhost/" }),
                (ProviderType.SupabaseOASIS, new NativeConnection { ["url"] = "https://localhost/", ["apiKey"] = "k" }),
                (ProviderType.PlanetScaleOASIS, new NativeConnection { ["host"] = "localhost", ["database"] = "d", ["username"] = "u", ["password"] = "p" }),
                (ProviderType.InfluxDBOASIS, new NativeConnection { ["url"] = "https://localhost/", ["token"] = "t", ["org"] = "o", ["bucket"] = "b" }),
                (ProviderType.PocketBaseOASIS, new NativeConnection { ["url"] = "https://localhost/", ["email"] = "e", ["password"] = "p" }),
                (ProviderType.TursoOASIS, new NativeConnection { ["url"] = "libsql://localhost/" }),
                (ProviderType.CockroachDBOASIS, new NativeConnection { ["host"] = "localhost", ["database"] = "d", ["username"] = "u", ["password"] = "p" }),
                (ProviderType.MinIOOASIS, new NativeConnection { ["endpoint"] = "https://localhost/", ["accessKeyId"] = "k", ["secretAccessKey"] = "s" }),
                (ProviderType.ValKeyOASIS, new NativeConnection { ["host"] = "localhost", ["password"] = "p", ["patterns"] = "a:*" }),
                (ProviderType.KeyDBOASIS, new NativeConnection { ["host"] = "localhost", ["password"] = "p", ["patterns"] = "a:*" }),
                (ProviderType.DragonflyOASIS, new NativeConnection { ["host"] = "localhost", ["password"] = "p", ["patterns"] = "a:*" }),
                (ProviderType.GarnetOASIS, new NativeConnection { ["host"] = "localhost", ["password"] = "p", ["patterns"] = "a:*" }),
                (ProviderType.GoogleCloudOASIS, new NativeConnection { ["endpoint"] = "https://localhost/", ["accessToken"] = "t" }),
                (ProviderType.AzureStorageOASIS, new NativeConnection { ["url"] = "https://localhost/", ["accountName"] = "a", ["accountKey"] = "aw==" }),
                (ProviderType.NeonOASIS, new NativeConnection { ["host"] = "localhost", ["database"] = "d", ["username"] = "u", ["password"] = "p" }),
                (ProviderType.NileOASIS, new NativeConnection { ["host"] = "localhost", ["database"] = "d", ["username"] = "u", ["password"] = "p" }),
                (ProviderType.FlyIOOASIS, new NativeConnection { ["host"] = "localhost", ["database"] = "d", ["username"] = "u", ["password"] = "p" }),
                (ProviderType.MilvusOASIS, new NativeConnection { ["endpoint"] = "https://localhost/" }),
                (ProviderType.ZillizOASIS, new NativeConnection { ["endpoint"] = "https://localhost/" }),
                (ProviderType.AWSS3OASIS, new NativeConnection { ["endpoint"] = "https://localhost/", ["accessKeyId"] = "k", ["secretAccessKey"] = "s" }),
                (ProviderType.AWSOASIS, new NativeConnection { ["region"] = "us-east-1", ["accountId"] = "000000000000", ["accessKeyId"] = "k", ["secretAccessKey"] = "s", ["endpoint"] = "https://localhost/" }),
                (ProviderType.PouchDBOASIS, new NativeConnection { ["url"] = "https://localhost/" }),
                (ProviderType.ArcadeDBOASIS, new NativeConnection { ["url"] = "https://localhost/", ["username"] = "u", ["password"] = "p", ["database"] = "d" }),
                (ProviderType.TigrisOASIS, new NativeConnection { ["endpoint"] = "https://localhost/", ["accessKeyId"] = "k", ["secretAccessKey"] = "s" }),
                (ProviderType.UpstashOASIS, new NativeConnection { ["url"] = "https://localhost/", ["token"] = "t", ["patterns"] = "a:*" }),
                (ProviderType.PineconeOASIS, new NativeConnection { ["indexHost"] = "https://localhost/", ["apiKey"] = "k" }),
                (ProviderType.RavenDBOASIS, new NativeConnection { ["url"] = "https://localhost/", ["database"] = "d" }),
                (ProviderType.PgVectorOASIS, new NativeConnection { ["host"] = "localhost", ["database"] = "d", ["username"] = "u", ["password"] = "p" }),
                (ProviderType.VercelKVOASIS, new NativeConnection { ["url"] = "https://localhost/", ["token"] = "t", ["patterns"] = "a:*" }),
                (ProviderType.QuestDBOASIS, new NativeConnection { ["url"] = "https://localhost/" }),
                (ProviderType.BigQueryOASIS, new NativeConnection { ["projectId"] = "p", ["dataset"] = "d", ["accessToken"] = "t", ["endpoint"] = "https://localhost/" }),
                (ProviderType.OracleDBOASIS, new NativeConnection { ["host"] = "localhost", ["serviceName"] = "s", ["username"] = "u", ["password"] = "p" }),
                (ProviderType.CouchbaseOASIS, new NativeConnection { ["url"] = "https://localhost/", ["bucket"] = "b", ["username"] = "u", ["password"] = "p" }),
                (ProviderType.AzureCosmosDBOASIS, new NativeConnection { ["endpoint"] = "https://localhost:8081/", ["key"] = "k", ["database"] = "d" }),
                (ProviderType.SOLIDOASIS, new NativeConnection { ["podUrl"] = "https://localhost/", ["containers"] = "x" }),
                (ProviderType.ActivityPubOASIS, new NativeConnection { ["instanceUrl"] = "https://localhost", ["accessToken"] = "t" }),
                (ProviderType.IPFSOASIS, new NativeConnection { ["apiUrl"] = "https://localhost:5001/", ["paths"] = "/ipfs/Qm" }),
                (ProviderType.SolanaOASIS, new NativeConnection { ["rpcUrl"] = "https://localhost/", ["programs"] = new Solnet.Wallet.Account().PublicKey.Key }),
            };

            foreach (var (type, connection) in connections)
            {
                var result = await NativeImportReaders.Create(type).ListNativeDataSourcesAsync(connection);
                Assert.True(result.IsError, $"{type} accepted an internal address");
                Assert.True(result.Message.Contains("internal name") || result.Message.Contains("not a public address") || result.Message.Contains("name a region") || result.Message.Contains("is not accepted"), $"{type}: {result.Message}");
            }
        }
    }
}
