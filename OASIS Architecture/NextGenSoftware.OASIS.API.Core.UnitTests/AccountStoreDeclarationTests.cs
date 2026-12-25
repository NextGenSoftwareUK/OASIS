using System.Text.RegularExpressions;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>Reads every provider's source, so a store can only be given an account's secrets on purpose.</summary>
public sealed class AccountStoreDeclarationTests
{
    [Fact]
    public void OnlyTheListedProvidersDeclareThemselvesPrivate()
    {
        DirectoryInfo? root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !Directory.Exists(Path.Combine(root.FullName, "Providers", "Storage")))
            root = root.Parent;
        Assert.NotNull(root);

        var declared = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string file in Directory.EnumerateFiles(Path.Combine(root!.FullName, "Providers"), "*.cs", SearchOption.AllDirectories))
        {
            string[] parts = file.Split(Path.DirectorySeparatorChar);
            if (parts.Contains("bin") || parts.Contains("obj") || parts.Contains("TestProjects"))
                continue;
            foreach (Match match in Regex.Matches(File.ReadAllText(file), @"class\s+(\w+)\s*:[^{]*\bIPrivateAccountStore\b"))
                declared.Add(match.Groups[1].Value);
        }

        Assert.Equal(new[]
        {
            "AWSS3OASIS", "AlgoliaOASIS", "AppwriteOASIS", "ArangoDBOASIS", "ArcadeDBOASIS", "AzureCosmosDBOASIS",
            "AzureStorageOASIS", "BigQueryOASIS", "CassandraOASIS", "ChromaOASIS", "ClickHouseOASIS",
            "CloudflareD1OASIS", "CloudflareOASIS", "ConvexOASIS", "CouchDBOASIS", "CouchbaseOASIS", "DaprOASIS",
            "DatabricksOASIS", "DenoDeployOASIS", "DruidOASIS", "DuckDBOASIS", "DynamoDBOASIS",
            "ElasticsearchOASIS", "FastlyOASIS", "FaunaOASIS", "FirebaseOASIS", "GoogleCloudOASIS",
            "InfluxDBOASIS", "LanceDBOASIS", "LitestreamOASIS", "LocalFileOASIS", "MarqoOASIS", "MeilisearchOASIS",
            "MemcachedOASIS", "MilvusOASIS", "MinIOOASIS", "MongoDBOASIS", "NATSJetStreamOASIS", "Neo4jOASIS",
            "NetlifyBlobsOASIS", "OpenSearchOASIS", "OracleDBOASIS", "OracleObjectStorageOASIS", "PgVectorOASIS",
            "PineconeOASIS", "PinotOASIS", "PlanetScaleOASIS", "PocketBaseOASIS", "PostgreSQLOASIS",
            "PouchDBOASIS", "QdrantOASIS", "QuestDBOASIS", "RavenDBOASIS", "RedisOASIS", "RedshiftOASIS",
            "SQLLiteDBOASIS", "SQLServerDBOASIS", "ScyllaDBOASIS", "SnowflakeOASIS", "SolrOASIS", "SupabaseOASIS",
            "SurrealDBOASIS", "TigrisOASIS", "TursoOASIS", "TypesenseOASIS", "UpstashOASIS", "VercelKVOASIS",
            "WeaviateOASIS", "XataOASIS", "ZillizOASIS"
        }, declared);
    }
}
