using System;
using System.Linq;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Providers.DecentralandOASIS;
using NextGenSoftware.OASIS.API.Providers.DiscordOASIS;
using NextGenSoftware.OASIS.API.Providers.LivepeerOASIS;
using NextGenSoftware.OASIS.API.Providers.PinataOASIS;
using NextGenSoftware.OASIS.API.Providers.PushProtocolOASIS;
using NextGenSoftware.OASIS.API.Providers.LayerZeroOASIS;
using NextGenSoftware.OASIS.API.Providers.ReclaimProtocolOASIS;
using NextGenSoftware.OASIS.API.Providers.WorldIDOASIS;
using NextGenSoftware.OASIS.API.Providers.WakuOASIS;
using NextGenSoftware.OASIS.API.Providers.TheGraphOASIS;
using NextGenSoftware.OASIS.API.Providers.SubqueryOASIS;
using NextGenSoftware.OASIS.API.Providers.SelfProtocolOASIS;
using NextGenSoftware.OASIS.API.Providers.HolonymOASIS;
using NextGenSoftware.OASIS.API.Providers.CivicOASIS;
using NextGenSoftware.OASIS.API.Providers.MapLibreOASIS;
using NextGenSoftware.OASIS.API.Providers.GOMapOASIS;
using NextGenSoftware.OASIS.API.Providers.TRONOASIS;
using NextGenSoftware.OASIS.API.Providers.TheSandboxOASIS;
using NextGenSoftware.OASIS.API.Providers.PolygonIDOASIS;
using NextGenSoftware.OASIS.API.Providers.SEEDSOASIS;
using NextGenSoftware.OASIS.API.Providers.IntelOpenVINOOASIS;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;

public static class CqlReviewedNetworkReadSourceRegistration
{
    public static void AddReviewedNetworkReadSources(this IServiceCollection services, IConfiguration configuration, bool sandboxEnabled = false)
    {
        if (configuration["CQL_PGVECTOR_LOCAL_READER_PASSWORD"] is string pgVectorSecret)
        {
            if (!sandboxEnabled || !System.Text.RegularExpressions.Regex.IsMatch(pgVectorSecret, @"\A[0-9a-f]{64}\z"))
                throw new InvalidOperationException("Explicit sandbox mode and an owned pgvector reader are required.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.PgVectorOASIS.PgVectorOASIS.ForOwnedSandboxQueries(pgVectorSecret)));
        }

        var motherDuckDatabase = configuration["CQL_MOTHERDUCK_QUERY_DATABASE"];
        var motherDuckReader = configuration["CQL_MOTHERDUCK_QUERY_READER_TOKEN"];
        var motherDuckProbe = configuration["CQL_MOTHERDUCK_QUERY_PROBE_ID"];
        if (motherDuckDatabase != null || motherDuckReader != null || motherDuckProbe != null)
        {
            if (string.IsNullOrWhiteSpace(motherDuckDatabase) || string.IsNullOrWhiteSpace(motherDuckReader) ||
                !Guid.TryParseExact(motherDuckProbe, "D", out var motherDuckProbeId) || motherDuckProbeId == Guid.Empty)
                throw new InvalidOperationException("Managed MotherDuck CQL requires its database, restricted reader and public probe.");

            services.AddSingleton<CqlReadSourceProfile>(sp =>
            {
                var catalogue = sp.GetServices<CqlPublicReadCatalogue>()
                    .SingleOrDefault(policy => policy.Provider == ProviderType.MotherDuckOASIS)
                    ?? throw new InvalidOperationException("Managed MotherDuck CQL requires an explicit public read catalogue.");
                return new CqlReadSourceProfile(new Providers.MotherDuckOASIS.MotherDuckQuerySource(
                    motherDuckDatabase, motherDuckReader, motherDuckProbeId, catalogue.CopyRecordIds().ToHashSet()));
            });
        }

        var zillizOrigin = configuration["CQL_ZILLIZ_QUERY_ORIGIN"];
        var zillizReader = configuration["CQL_ZILLIZ_QUERY_READER_TOKEN"];
        var zillizProbe = configuration["CQL_ZILLIZ_QUERY_PROBE_ID"];
        if (zillizOrigin != null || zillizReader != null || zillizProbe != null)
        {
            if (string.IsNullOrWhiteSpace(zillizOrigin) || string.IsNullOrWhiteSpace(zillizReader) ||
                !Guid.TryParseExact(zillizProbe, "D", out var zillizProbeId) || zillizProbeId == Guid.Empty)
                throw new InvalidOperationException("Managed Zilliz CQL requires its reviewed origin, restricted reader and probe.");

            services.AddSingleton<CqlReadSourceProfile>(sp =>
            {
                var catalogue = sp.GetServices<CqlPublicReadCatalogue>()
                    .SingleOrDefault(policy => policy.Provider == ProviderType.ZillizOASIS)
                    ?? throw new InvalidOperationException("Managed Zilliz CQL requires an explicit public read catalogue.");
                return new CqlReadSourceProfile(new Providers.ZillizOASIS.ZillizQuerySource(
                    zillizOrigin, zillizReader, zillizProbeId, catalogue.CopyRecordIds().ToHashSet()));
            });
        }

        if (configuration["CQL_MILVUS_LOCAL_READER_PASSWORD"] is string milvusSecret)
        {
            if (!sandboxEnabled || !System.Text.RegularExpressions.Regex.IsMatch(milvusSecret, @"\AAa7![0-9a-f]{24}\z"))
                throw new InvalidOperationException("Explicit sandbox mode and an owned Milvus reader are required.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.MilvusOASIS.MilvusOASIS.ForOwnedSandboxQueries(milvusSecret)));
        }

        if (configuration["CQL_MINIO_LOCAL_READER_PASSWORD"] is string minioSecret)
        {
            if (!sandboxEnabled || !System.Text.RegularExpressions.Regex.IsMatch(minioSecret, @"\A[0-9a-f]{48}\z") ||
                !Guid.TryParseExact(configuration["CQL_MINIO_LOCAL_PROBE_ID"], "D", out var minioProbe) ||
                minioProbe == Guid.Empty)
                throw new InvalidOperationException("Explicit sandbox mode and an owned MinIO reader and probe are required.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.MinIOOASIS.MinIOOASIS.ForOwnedSandboxQueries(minioSecret, minioProbe)));
        }

        if (configuration["CQL_ARCADEDB_LOCAL_READER_PASSWORD"] is string arcadeSecret)
        {
            if (!sandboxEnabled || !System.Text.RegularExpressions.Regex.IsMatch(arcadeSecret, @"\A[0-9a-f]{64}\z"))
                throw new InvalidOperationException("Explicit sandbox mode and an owned ArcadeDB reader are required.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.ArcadeDBOASIS.ArcadeDBOASIS.ForOwnedSandboxQueries(arcadeSecret)));
        }

        if (configuration["CQL_MARQO_LOCAL_CATALOGUE"] is string marqoCatalogue)
        {
            if (!sandboxEnabled)
                throw new InvalidOperationException("Explicit sandbox mode is required for the owned Marqo catalogue.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.MarqoOASIS.MarqoOASIS.ForOwnedSandboxQueries(marqoCatalogue)));
        }

        if (configuration["CQL_TURSO_LOCAL_READER_TOKEN"] is string tursoToken)
        {
            var tursoCatalogue = configuration["CQL_TURSO_LOCAL_CATALOGUE"];
            if (!sandboxEnabled || !System.Text.RegularExpressions.Regex.IsMatch(tursoToken, @"\A[A-Za-z0-9_-]{4,256}\.[A-Za-z0-9_-]{4,512}\.[A-Za-z0-9_-]{86}\z") ||
                string.IsNullOrWhiteSpace(tursoCatalogue))
                throw new InvalidOperationException("Explicit sandbox mode and an owned Turso reader and catalogue are required.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.TursoOASIS.TursoOASIS.ForOwnedSandboxQueries(tursoToken, tursoCatalogue)));
        }

        if (configuration["CQL_CASSANDRA_LOCAL_READER_PASSWORD"] is string cassandraSecret)
        {
            if (!sandboxEnabled || !System.Text.RegularExpressions.Regex.IsMatch(cassandraSecret, @"\A[0-9a-f]{64}\z") ||
                !Guid.TryParseExact(configuration["CQL_CASSANDRA_LOCAL_PROBE_ID"], "D", out var cassandraProbe) ||
                cassandraProbe == Guid.Empty)
                throw new InvalidOperationException("Explicit sandbox mode and an owned Cassandra reader and probe are required.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.CassandraOASIS.CassandraOASIS.ForOwnedSandboxQueries(cassandraSecret, cassandraProbe)));
        }

        if (configuration["CQL_POSTGRESQL_LOCAL_READER_PASSWORD"] is string postgresSecret)
        {
            if (!sandboxEnabled || !System.Text.RegularExpressions.Regex.IsMatch(postgresSecret, @"\A[0-9a-f]{64}\z"))
                throw new InvalidOperationException("Explicit sandbox mode and an owned PostgreSQL reader are required.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS.PostgreSQLOASIS.ForOwnedSandboxQueries(postgresSecret)));
        }

        if (configuration["CQL_OPENSEARCH_LOCAL_READER_PASSWORD"] is string openSearchKey)
        {
            var certificate = configuration["CQL_OPENSEARCH_LOCAL_CERT_SHA256"];
            if (!sandboxEnabled || !System.Text.RegularExpressions.Regex.IsMatch(certificate ?? string.Empty, @"\A[0-9a-f]{64}\z") || !System.Text.RegularExpressions.Regex.IsMatch(openSearchKey, @"\A[0-9a-f]{64}\z") ||
                !Guid.TryParseExact(configuration["CQL_OPENSEARCH_LOCAL_PROBE_ID"], "D", out var openSearchProbe) ||
                openSearchProbe == Guid.Empty)
                throw new InvalidOperationException("Explicit sandbox mode and an owned OpenSearch reader and probe are required.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.OpenSearchOASIS.OpenSearchOASIS.ForOwnedSandboxQueries(openSearchKey, certificate, openSearchProbe)));
        }

        if (configuration["CQL_ELASTICSEARCH_LOCAL_READER_PASSWORD"] is string elasticsearchKey)
        {
            if (!sandboxEnabled || !System.Text.RegularExpressions.Regex.IsMatch(elasticsearchKey, @"\A[0-9a-f]{64}\z") ||
                !Guid.TryParseExact(configuration["CQL_ELASTICSEARCH_LOCAL_PROBE_ID"], "D", out var elasticsearchProbe) ||
                elasticsearchProbe == Guid.Empty)
                throw new InvalidOperationException("Explicit sandbox mode and an owned Elasticsearch reader and probe are required.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.ElasticsearchOASIS.ElasticsearchOASIS.ForOwnedSandboxQueries(elasticsearchKey, elasticsearchProbe)));
        }

        if (configuration["CQL_TIMESCALE_LOCAL_READER_PASSWORD"] is string timescaleSecret)
        {
            if (!sandboxEnabled || !System.Text.RegularExpressions.Regex.IsMatch(timescaleSecret, @"\A[0-9a-f]{64}\z"))
                throw new InvalidOperationException("Explicit sandbox mode and an owned TimescaleDB reader are required.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.TimescaleDBOASIS.TimescaleDBOASIS.ForOwnedTimescaleSandboxQueries(timescaleSecret)));
        }

        if (configuration["CQL_RAVENDB_LOCAL_PROBE_ID"] is string ravenProbe)
        {
            if (!sandboxEnabled || !Guid.TryParseExact(ravenProbe, "D", out var ravenProbeId) || ravenProbeId == Guid.Empty)
                throw new InvalidOperationException("Explicit sandbox mode and an owned RavenDB probe are required.");
            const string ravenReaderKey = "cql-ravendb-owned-reader";
            services.AddKeyedSingleton<System.Security.Cryptography.X509Certificates.X509Certificate2>(ravenReaderKey, (_, _) =>
                System.Security.Cryptography.X509Certificates.X509CertificateLoader.LoadPkcs12FromFile(
                    "/run/oasis-ravendb-reader.pfx", "", System.Security.Cryptography.X509Certificates.X509KeyStorageFlags.EphemeralKeySet));
            services.AddSingleton<CqlReadSourceProfile>(provider => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.RavenDBOASIS.RavenDBOASIS.ForOwnedSandboxQueries(
                    provider.GetRequiredKeyedService<System.Security.Cryptography.X509Certificates.X509Certificate2>(ravenReaderKey),
                    ravenProbeId)));
        }

        if (configuration["CQL_COCKROACHDB_LOCAL_READER_PASSWORD"] is string cockroachPassword)
        {
            if (!sandboxEnabled || !System.Text.RegularExpressions.Regex.IsMatch(cockroachPassword, @"\A[0-9a-f]{64}\z") ||
                !Guid.TryParseExact(configuration["CQL_COCKROACHDB_LOCAL_PROBE_ID"], "D", out var cockroachProbe) ||
                cockroachProbe == Guid.Empty)
                throw new InvalidOperationException("Explicit sandbox mode and an owned CockroachDB reader and probe are required.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.CockroachDBOASIS.CockroachDBOASIS.ForOwnedSandboxQueries(cockroachPassword, cockroachProbe)));
        }

        if (configuration["CQL_SURREALDB_LOCAL_READER_PASSWORD"] is string surrealDbKey)
        {
            if (!sandboxEnabled || !System.Text.RegularExpressions.Regex.IsMatch(surrealDbKey, @"\A[0-9a-f]{64}\z") ||
                !Guid.TryParseExact(configuration["CQL_SURREALDB_LOCAL_PROBE_ID"], "D", out var surrealDbProbe) ||
                surrealDbProbe == Guid.Empty)
                throw new InvalidOperationException("Explicit sandbox mode and an owned SurrealDB reader and probe are required.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.SurrealDBOASIS.SurrealDBOASIS.ForOwnedSandboxQueries(surrealDbKey, surrealDbProbe)));
        }

        if (configuration["CQL_SOLR_LOCAL_READER_PASSWORD"] is string solrKey)
        {
            if (!sandboxEnabled || !System.Text.RegularExpressions.Regex.IsMatch(solrKey, @"\A[0-9a-f]{64}\z") ||
                !Guid.TryParseExact(configuration["CQL_SOLR_LOCAL_PROBE_ID"], "D", out var solrProbe) ||
                solrProbe == Guid.Empty)
                throw new InvalidOperationException("Explicit sandbox mode and an owned Solr reader and probe are required.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.SolrOASIS.SolrOASIS.ForOwnedSandboxQueries(solrKey, solrProbe)));
        }

        if (configuration["CQL_GARNET_LOCAL_READER_PASSWORD"] is string garnetSecret)
        {
            if (!sandboxEnabled || !System.Text.RegularExpressions.Regex.IsMatch(garnetSecret, @"\A[0-9a-f]{64}\z") ||
                !Guid.TryParseExact(configuration["CQL_GARNET_LOCAL_PROBE_ID"], "D", out var garnetProbe) ||
                garnetProbe == Guid.Empty)
                throw new InvalidOperationException("Explicit sandbox mode and an owned Garnet reader and probe are required.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.GarnetOASIS.GarnetOASIS.ForOwnedSandboxQueries(garnetSecret, garnetProbe)));
        }

        if (configuration["CQL_DYNAMODB_LOCAL_QUERY_SOURCE"] is string dynamoLocal)
        {
            if (!sandboxEnabled || dynamoLocal != "true")
                throw new InvalidOperationException("Explicit sandbox mode is required for the owned DynamoDB query source.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.DynamoDBOASIS.DynamoDBOASIS.ForOwnedSandboxQueries()));
        }

        if (configuration["CQL_PINOT_LOCAL_CATALOGUE"] is string pinotCatalogue)
        {
            if (!sandboxEnabled)
                throw new InvalidOperationException("Explicit sandbox mode is required for the owned Pinot catalogue.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.PinotOASIS.PinotOASIS.ForOwnedSandboxQueries(pinotCatalogue)));
        }

        if (configuration["CQL_DRUID_LOCAL_CATALOGUE"] is string druidCatalogue)
        {
            if (!sandboxEnabled)
                throw new InvalidOperationException("Explicit sandbox mode is required for the owned Druid catalogue.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.DruidOASIS.DruidOASIS.ForOwnedSandboxQueries(druidCatalogue)));
        }

        if (configuration["CQL_SQLSERVER_LOCAL_READER_PASSWORD"] is string sqlServerKey)
        {
            if (!sandboxEnabled || !System.Text.RegularExpressions.Regex.IsMatch(sqlServerKey, @"\AOwned1!Aa-[0-9a-f]{52}\z") ||
                !Guid.TryParseExact(configuration["CQL_SQLSERVER_LOCAL_PROBE_ID"], "D", out var sqlServerProbe) ||
                sqlServerProbe == Guid.Empty)
                throw new InvalidOperationException("Explicit sandbox mode and an owned SQL Server reader and probe are required.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.SQLServerDBOASIS.SQLServerDBOASIS.ForOwnedSandboxQueries(sqlServerKey, sqlServerProbe)));
        }

        if (configuration["CQL_CLICKHOUSE_LOCAL_READER_PASSWORD"] is string clickHousePassword)
        {
            if (!sandboxEnabled || !System.Text.RegularExpressions.Regex.IsMatch(clickHousePassword, @"\A[0-9a-f]{64}\z") ||
                !Guid.TryParseExact(configuration["CQL_CLICKHOUSE_LOCAL_PROBE_ID"], "D", out var clickHouseProbe) ||
                clickHouseProbe == Guid.Empty)
                throw new InvalidOperationException("Explicit sandbox mode and an owned ClickHouse reader and probe are required.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.ClickHouseOASIS.ClickHouseOASIS.ForOwnedSandboxQueries(clickHousePassword, clickHouseProbe)));
        }

        if (configuration["CQL_WEAVIATE_LOCAL_READER_KEY"] is string weaviateKey)
        {
            if (!sandboxEnabled || !System.Text.RegularExpressions.Regex.IsMatch(weaviateKey, @"\A[0-9a-f]{64}\z") ||
                !Guid.TryParseExact(configuration["CQL_WEAVIATE_LOCAL_PROBE_ID"], "D", out var weaviateProbe) ||
                weaviateProbe == Guid.Empty)
                throw new InvalidOperationException("Explicit sandbox mode and an owned Weaviate reader and probe are required.");
            const string weaviateClientKey = "cql-weaviate-owned-reader";
            services.AddKeyedSingleton<System.Net.Http.HttpClient>(weaviateClientKey, (_, _) =>
                new System.Net.Http.HttpClient(new System.Net.Http.HttpClientHandler
                    { AllowAutoRedirect = false, UseProxy = false }));
            services.AddSingleton<CqlReadSourceProfile>(provider => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.WeaviateOASIS.WeaviateQuerySource.ForOwnedSandboxQueries(
                    provider.GetRequiredKeyedService<System.Net.Http.HttpClient>(weaviateClientKey), weaviateKey, weaviateProbe)));
        }

        if (configuration["CQL_MEILISEARCH_LOCAL_READER_KEY"] is string meilisearchKey)
        {
            if (!sandboxEnabled || !System.Text.RegularExpressions.Regex.IsMatch(meilisearchKey, @"\A[0-9a-f]{64}\z") ||
                !Guid.TryParseExact(configuration["CQL_MEILISEARCH_LOCAL_PROBE_ID"], "D", out var meilisearchProbe) ||
                meilisearchProbe == Guid.Empty)
                throw new InvalidOperationException("Explicit sandbox mode and an owned Meilisearch reader and probe are required.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.MeilisearchOASIS.MeilisearchOASIS.ForOwnedSandboxQueries(meilisearchKey, meilisearchProbe)));
        }

        if (configuration["CQL_QDRANT_LOCAL_READER_TOKEN"] is string qdrantToken)
        {
            if (!sandboxEnabled || !System.Text.RegularExpressions.Regex.IsMatch(qdrantToken, @"\A[A-Za-z0-9_-]{1,1024}\.[A-Za-z0-9_-]{1,2048}\.[A-Za-z0-9_-]{1,1024}\z") ||
                !Guid.TryParseExact(configuration["CQL_QDRANT_LOCAL_PROBE_ID"], "D", out var qdrantProbe) ||
                qdrantProbe == Guid.Empty)
                throw new InvalidOperationException("Explicit sandbox mode and an owned Qdrant reader and probe are required.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.QdrantOASIS.QdrantOASIS.ForOwnedSandboxQueries(qdrantToken, qdrantProbe)));
        }

        if (configuration["CQL_CHROMA_LOCAL_READER_KEY"] is string chromaKey)
        {
            if (!sandboxEnabled || !System.Text.RegularExpressions.Regex.IsMatch(chromaKey, @"\A[0-9a-f]{64}\z") ||
                !Guid.TryParseExact(configuration["CQL_CHROMA_LOCAL_PROBE_ID"], "D", out var chromaProbe) ||
                !Guid.TryParseExact(configuration["CQL_CHROMA_LOCAL_COLLECTION_ID"], "D", out var chromaCollection) ||
                chromaProbe == Guid.Empty || chromaCollection == Guid.Empty)
                throw new InvalidOperationException("Explicit sandbox mode and an exact owned Chroma catalogue are required.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.ChromaOASIS.ChromaOASIS.ForOwnedSandboxQueries(chromaKey, chromaCollection, chromaProbe)));
        }

        if (sandboxEnabled)
        {
            Register(services, configuration["CQL_POLYGON_HEADER_CATALOGUE_OWNER"], "Polygon public block headers",
                owner => NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.ReviewedEvmHeaderQuerySource.ForReviewedTeachingCatalogue(NextGenSoftware.OASIS.API.Core.Enums.ProviderType.PolygonOASIS, owner));
            Register(services, configuration["CQL_ARBITRUM_HEADER_CATALOGUE_OWNER"], "Arbitrum public block headers",
                owner => NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.ReviewedEvmHeaderQuerySource.ForReviewedTeachingCatalogue(NextGenSoftware.OASIS.API.Core.Enums.ProviderType.ArbitrumOASIS, owner));
        }

        if (configuration["CQL_SCUTTLEBUTT_LOCAL_READER_TOKEN"] is string scuttlebuttToken)
        {
            var catalogue = configuration["CQL_SCUTTLEBUTT_LOCAL_CATALOGUE"];
            if (!sandboxEnabled || !System.Text.RegularExpressions.Regex.IsMatch(scuttlebuttToken, @"\A[0-9a-f]{64}\z") ||
                string.IsNullOrWhiteSpace(catalogue))
                throw new InvalidOperationException("Explicit sandbox mode and an owned Scuttlebutt reader and catalogue are required.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.ScuttlebuttOASIS.ScuttlebuttOASIS.ForOwnedSandboxQueries(scuttlebuttToken, catalogue)));
        }

        if (configuration["CQL_COUCHDB_LOCAL_READER_PASSWORD"] is string couchDbPassword)
        {
            if (!sandboxEnabled || !System.Text.RegularExpressions.Regex.IsMatch(couchDbPassword, @"\A[0-9a-f]{64}\z") ||
                !Guid.TryParseExact(configuration["CQL_COUCHDB_LOCAL_PROBE_ID"], "D", out var couchDbProbe) ||
                couchDbProbe == Guid.Empty)
                throw new InvalidOperationException("Explicit sandbox mode and an owned CouchDB reader and probe are required.");
            const string couchDbClientKey = "cql-couchdb-owned-reader";
            var couchDbOrigin = new Uri("http://couchdb:5984/");
            services.AddKeyedSingleton<System.Net.Http.HttpClient>(couchDbClientKey, (_, _) =>
                new System.Net.Http.HttpClient(new CqlCouchDbReadSourceRegistration.ExactReadHandler(couchDbOrigin,
                    new System.Net.Http.HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })));
            services.AddSingleton<CqlReadSourceProfile>(provider => new CqlReadSourceProfile(
                new NextGenSoftware.OASIS.API.Providers.CouchDBOASIS.CouchDbQuerySource(couchDbOrigin.AbsoluteUri,
                    "oasis_reader", couchDbPassword, provider.GetRequiredKeyedService<System.Net.Http.HttpClient>(couchDbClientKey),
                    couchDbProbe)));
        }

        if (configuration["CQL_REDIS_LOCAL_READER_PASSWORD"] is string redisSecret)
        {
            if (!sandboxEnabled || !System.Text.RegularExpressions.Regex.IsMatch(redisSecret, @"\A[0-9a-f]{64}\z") ||
                !Guid.TryParseExact(configuration["CQL_REDIS_LOCAL_PROBE_ID"], "D", out var redisProbe) ||
                redisProbe == Guid.Empty)
                throw new InvalidOperationException("Explicit sandbox mode and an owned Redis reader and probe are required.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.RedisOASIS.RedisOASIS.ForOwnedRedisSandboxQueries(redisSecret, redisProbe)));
        }

        if (configuration["CQL_VALKEY_LOCAL_READER_PASSWORD"] is string valkeySecret)
        {
            if (!sandboxEnabled || !System.Text.RegularExpressions.Regex.IsMatch(valkeySecret, @"\A[0-9a-f]{64}\z") ||
                !Guid.TryParseExact(configuration["CQL_VALKEY_LOCAL_PROBE_ID"], "D", out var valkeyProbe) ||
                valkeyProbe == Guid.Empty)
                throw new InvalidOperationException("Explicit sandbox mode and an owned Valkey reader and probe are required.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.ValKeyOASIS.ValKeyOASIS.ForOwnedSandboxQueries(valkeySecret, valkeyProbe)));
        }

        if (configuration["CQL_ARANGODB_LOCAL_READER_PASSWORD"] is string arangodbKey)
        {
            if (!sandboxEnabled || !System.Text.RegularExpressions.Regex.IsMatch(arangodbKey, @"\A[0-9a-f]{64}\z") ||
                !Guid.TryParseExact(configuration["CQL_ARANGODB_LOCAL_PROBE_ID"], "D", out var arangodbProbe) ||
                arangodbProbe == Guid.Empty)
                throw new InvalidOperationException("Explicit sandbox mode and an owned ArangoDB reader and probe are required.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.ArangoDBOASIS.ArangoDBOASIS.ForOwnedSandboxQueries(arangodbKey, arangodbProbe)));
        }

        if (configuration["CQL_GOMAP_LOCAL_SOURCE_OWNER"] is string ownedGoMap)
        {
            if (!sandboxEnabled) throw new InvalidOperationException("Explicit sandbox mode is required for the owned GOMap catalogue.");
            Register(services, ownedGoMap, "Owned native GOMap route", GOMapRouteQuerySource.ForOwnedSandboxTeachingCatalogue);
        }

        if (configuration["CQL_SOLANA_SANDBOX_PUBLIC_SOURCE_JSON"] is string solanaSandboxSource)
        {
            if (!sandboxEnabled) throw new InvalidOperationException("Explicit sandbox mode is required for the Solana public source.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.SolanaPublicAccountMetadataSource.FromJson(solanaSandboxSource)));
        }

        if (configuration["CQL_INFLUXDB_LOCAL_READER_TOKEN"] is string influxReader)
        {
            if (!sandboxEnabled || !System.Text.RegularExpressions.Regex.IsMatch(influxReader, @"\A[A-Za-z0-9_-]{64,128}={0,2}\z") ||
                !Guid.TryParseExact(configuration["CQL_INFLUXDB_LOCAL_PROBE_ID"], "D", out var influxProbe) ||
                influxProbe == Guid.Empty)
                throw new InvalidOperationException("Explicit sandbox mode and an owned InfluxDB reader and probe are required.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                new NextGenSoftware.OASIS.API.Providers.InfluxDBOASIS.InfluxDBOASIS(
                    "http://influxdb:8086", influxReader, "oasis", "public_catalogue", influxProbe)));
        }

        if (configuration["CQL_POCKETBASE_LOCAL_READER_TOKEN"] is string pocketBaseToken)
        {
            if (!sandboxEnabled || !System.Text.RegularExpressions.Regex.IsMatch(pocketBaseToken, @"\A[A-Za-z0-9_-]{1,1024}\.[A-Za-z0-9_-]{1,2048}\.[A-Za-z0-9_-]{1,1024}\z") ||
                !Guid.TryParseExact(configuration["CQL_POCKETBASE_LOCAL_PROBE_ID"], "D", out var pocketBaseProbe) ||
                pocketBaseProbe == Guid.Empty)
                throw new InvalidOperationException("Explicit sandbox mode and an owned PocketBase reader and probe are required.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.PocketBaseOASIS.PocketBaseOASIS.ForOwnedSandboxQueries(pocketBaseToken, pocketBaseProbe)));
        }

        if (configuration["CQL_TYPESENSE_LOCAL_READER_KEY"] is string typesenseKey)
        {
            if (!sandboxEnabled || !System.Text.RegularExpressions.Regex.IsMatch(typesenseKey, @"\A[A-Za-z0-9_-]{16,128}\z") ||
                !Guid.TryParseExact(configuration["CQL_TYPESENSE_LOCAL_PROBE_ID"], "D", out var typesenseProbe) ||
                typesenseProbe == Guid.Empty)
                throw new InvalidOperationException("Explicit sandbox mode and an owned Typesense reader and probe are required.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.TypesenseOASIS.TypesenseOASIS.ForOwnedSandboxQueries(typesenseKey, typesenseProbe)));
        }

        if (configuration["CQL_KEYDB_LOCAL_READER_PASSWORD"] is string keydbSecret)
        {
            if (!sandboxEnabled || !System.Text.RegularExpressions.Regex.IsMatch(keydbSecret, @"\A[0-9a-f]{64}\z") ||
                !Guid.TryParseExact(configuration["CQL_KEYDB_LOCAL_PROBE_ID"], "D", out var keydbProbe) ||
                keydbProbe == Guid.Empty)
                throw new InvalidOperationException("Explicit sandbox mode and an owned KeyDB reader and probe are required.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.KeyDBOASIS.KeyDBOASIS.ForOwnedSandboxQueries(keydbSecret, keydbProbe)));
        }

        if (configuration["CQL_DRAGONFLY_LOCAL_READER_PASSWORD"] is string dragonflySecret)
        {
            if (!sandboxEnabled || !System.Text.RegularExpressions.Regex.IsMatch(dragonflySecret, @"\A[0-9a-f]{64}\z") ||
                !Guid.TryParseExact(configuration["CQL_DRAGONFLY_LOCAL_PROBE_ID"], "D", out var dragonflyProbe) ||
                dragonflyProbe == Guid.Empty)
                throw new InvalidOperationException("Explicit sandbox mode and an owned Dragonfly reader and probe are required.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.DragonflyOASIS.DragonflyOASIS.ForOwnedSandboxQueries(dragonflySecret, dragonflyProbe)));
        }

        if (configuration["CQL_MEMCACHED_LOCAL_PROBE_ID"] is string memcachedProbe)
        {
            if (!sandboxEnabled || !Guid.TryParseExact(memcachedProbe, "D", out var memcachedProbeId) ||
                memcachedProbeId == Guid.Empty)
                throw new InvalidOperationException("Explicit sandbox mode and an owned Memcached probe are required.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.MemcachedOASIS.MemcachedOASIS.ForOwnedSandboxQueries(memcachedProbeId)));
        }

        if (configuration["CQL_ORACLE_LOCAL_READER_PASSWORD"] is string oraclePassword)
        {
            if (!sandboxEnabled || !System.Text.RegularExpressions.Regex.IsMatch(oraclePassword, @"\AAa9[0-9a-f]{24}\z") ||
                !Guid.TryParseExact(configuration["CQL_ORACLE_LOCAL_PROBE_ID"], "D", out var oracleProbe) ||
                oracleProbe == Guid.Empty)
                throw new InvalidOperationException("Explicit sandbox mode and an owned Oracle Database reader and probe are required.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.OracleDBOASIS.OracleDBOASIS.ForOwnedSandboxQueries(oraclePassword, oracleProbe)));
        }

        if (configuration["CQL_SCYLLADB_LOCAL_READER_PASSWORD"] is string scylladbSecret)
        {
            if (!sandboxEnabled || !System.Text.RegularExpressions.Regex.IsMatch(scylladbSecret, @"\A[0-9a-f]{64}\z") ||
                !Guid.TryParseExact(configuration["CQL_SCYLLADB_LOCAL_PROBE_ID"], "D", out var scylladbProbe) ||
                scylladbProbe == Guid.Empty)
                throw new InvalidOperationException("Explicit sandbox mode and an owned ScyllaDB reader and probe are required.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.ScyllaDBOASIS.ScyllaDBOASIS.ForOwnedSandboxQueries(scylladbSecret, scylladbProbe)));
        }

        if (configuration["CQL_ETHEREUM_SANDBOX_PUBLIC_SOURCE_JSON"] is string ethereumSandboxSource)
        {
            if (!sandboxEnabled) throw new InvalidOperationException("Explicit sandbox mode is required for the Ethereum public source.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.EthereumOASIS.EthereumPublicAccountMetadataSource.FromJson(ethereumSandboxSource)));
        }

        if (configuration.GetValue<bool>("CQL_LANCEDB_LOCAL_QUERY_SOURCE"))
        {
            if (!sandboxEnabled)
                throw new InvalidOperationException("Explicit sandbox mode is required for the owned LanceDB dataset.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.LanceDBOASIS.LanceDBOASIS.ForOwnedSandboxQueries()));
        }

        if (configuration["CQL_SAFE_SANDBOX_CATALOGUE_OWNER"] is string safeOwner)
        {
            if (!sandboxEnabled || !Guid.TryParseExact(safeOwner, "D", out var owner) || owner == Guid.Empty)
                throw new InvalidOperationException("Explicit sandbox mode and a Safe catalogue owner are required.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                new NextGenSoftware.OASIS.API.Providers.SafeOASIS.SafeIndexingQuerySource(
                    owner, ["base", "arb1", "oeth"], "base")));
        }

        if (configuration["CQL_TENDERLY_SANDBOX_PUBLIC_SOURCE_JSON"] is string tenderlySource)
        {
            if (!sandboxEnabled) throw new InvalidOperationException("Explicit sandbox mode is required for the Tenderly public source.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.TenderlyOASIS.TenderlyPolygonAccountMetadataSource.FromJson(tenderlySource)));
        }

        if (configuration["CQL_AWS_S3_SANDBOX_CATALOGUE_OWNER"] is string awsS3Owner)
        {
            if (!sandboxEnabled || !Guid.TryParseExact(awsS3Owner, "D", out var owner) || owner == Guid.Empty)
                throw new InvalidOperationException("Explicit sandbox mode and a public AWS S3 catalogue owner are required.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.AWSS3OASIS.AwsS3PublicMetadataSource.ForReviewedNoaaCatalogue(owner)));
        }

        if (configuration["CQL_COUCHBASE_LOCAL_READER_PASSWORD"] is string couchbaseKey)
        {
            if (!sandboxEnabled || !System.Text.RegularExpressions.Regex.IsMatch(couchbaseKey, @"\A[0-9a-f]{64}\z") ||
                !Guid.TryParseExact(configuration["CQL_COUCHBASE_LOCAL_PROBE_ID"], "D", out var couchbaseProbe) ||
                couchbaseProbe == Guid.Empty)
                throw new InvalidOperationException("Explicit sandbox mode and an owned Couchbase reader and probe are required.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.CouchbaseOASIS.CouchbaseOASIS.ForOwnedSandboxQueries(couchbaseKey, couchbaseProbe)));
        }

        if (configuration["CQL_D1_SANDBOX_CATALOGUE_OWNER"] is string d1Owner)
        {
            if (!sandboxEnabled || !Guid.TryParseExact(d1Owner, "D", out var owner) || owner == Guid.Empty)
                throw new InvalidOperationException("Explicit sandbox mode and a D1 Worker catalogue owner are required.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.CloudflareD1OASIS.D1WorkerSymbolQuerySource.ForOwnedSandbox(owner)));
        }

        if (configuration["CQL_APPWRITE_LOCAL_DOCUMENT_READER"] is string appwriteReader)
        {
            if (!sandboxEnabled || !System.Text.RegularExpressions.Regex.IsMatch(appwriteReader, @"\A[A-Za-z0-9_-]{32,512}\z") ||
                !Guid.TryParseExact(configuration["CQL_APPWRITE_LOCAL_PROBE"], "D", out var appwriteProbe) ||
                appwriteProbe == Guid.Empty)
                throw new InvalidOperationException("Explicit sandbox mode and an owned Appwrite reader and probe are required.");
            const string appwriteClientKey = "cql-appwrite-owned-reader";
            services.AddKeyedSingleton<System.Net.Http.HttpClient>(appwriteClientKey, (_, _) =>
                new System.Net.Http.HttpClient(new System.Net.Http.HttpClientHandler
                    { AllowAutoRedirect = false, UseProxy = false, UseCookies = false }));
            services.AddSingleton<CqlReadSourceProfile>(provider => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.AppwriteOASIS.AppwriteOASIS.ForOwnedSandboxQueries(
                    provider.GetRequiredKeyedService<System.Net.Http.HttpClient>(appwriteClientKey), appwriteReader, appwriteProbe)));
        }

        if (configuration["CQL_ANKR_CELO_CATALOGUE_OWNER"] is string ankrOwner)
        {
            if (!sandboxEnabled || !Guid.TryParseExact(ankrOwner, "D", out var owner) || owner == Guid.Empty)
                throw new InvalidOperationException("Ankr Celo metadata requires sandbox mode and a projection owner.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                new AnkrCeloFinalizedBlockQuerySource(owner)));
        }

        if (configuration["CQL_ZKSYNC_OS_VALIDATORS_JSON"] is string ssoValidators)
        {
            if (!sandboxEnabled || configuration["CQL_ZKSYNC_SSO_PUBLIC_SOURCE_JSON"] != null)
                throw new InvalidOperationException("Select only one reviewed ZKsync SSO source in sandbox mode.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                ReviewedNativeCatalogueQuerySource.ZkSyncOs(ssoValidators)));
        }

        var mapboxExport = configuration["CQL_MAPBOX_BASIC_STYLE_BASE64"];
        var mapboxOwnerSetting = configuration["CQL_MAPBOX_BASIC_STYLE_OWNER"];
        if (mapboxExport != null || mapboxOwnerSetting != null)
        {
            if (!sandboxEnabled || mapboxExport == null ||
                !Guid.TryParseExact(mapboxOwnerSetting, "D", out var mapboxOwner) ||
                mapboxOwner == Guid.Empty)
                throw new InvalidOperationException("The Mapbox export reader requires sandbox mode and an explicit owner.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                ReviewedNativeCatalogueQuerySource.MapboxBasicStyle(mapboxOwner, mapboxExport)));
        }

        if (configuration["CQL_ORION_SETTLEMENTS_JSON"] is string orionSettlements)
        {
            if (!sandboxEnabled)
                throw new InvalidOperationException("Reviewed Orion settlement metadata requires sandbox mode.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                ReviewedNativeCatalogueQuerySource.OrionSettlements(orionSettlements)));
        }

        if (configuration["CQL_INFURA_ETHEREUM_CATALOGUE_OWNER"] is string infuraOwner)
        {
            if (!sandboxEnabled || !Guid.TryParseExact(infuraOwner, "D", out var owner) || owner == Guid.Empty)
                throw new InvalidOperationException("Infura Ethereum metadata requires sandbox mode and a projection owner.");
            var project = configuration["CQL_INFURA_API_KEY"]
                ?? throw new InvalidOperationException("An Infura project ID is required for the reviewed Ethereum catalogue.");
            var projectSecret = configuration["CQL_INFURA_API_SECRET"];
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                new InfuraEthereumFinalizedBlockQuerySource(owner, project, projectSecret)));
        }

        if (configuration["CQL_QUICKNODE_SOLANA_CATALOGUE_OWNER"] is string quickNodeOwner)
        {
            if (!sandboxEnabled || !Guid.TryParseExact(quickNodeOwner, "D", out var owner) || owner == Guid.Empty ||
                configuration["CQL_QUICKNODE_PUBLIC_SOURCE_JSON"] != null)
                throw new InvalidOperationException("QuickNode Solana requires sandbox mode, a catalogue owner and exclusive source selection.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(new QuickNodeSolanaAccountQuerySource(owner)));
        }

        if (configuration["CQL_AZTEC_FINALIZED_CATALOGUE_OWNER"] is string aztecOwner)
        {
            if (!sandboxEnabled || !Guid.TryParseExact(aztecOwner, "D", out var owner) || owner == Guid.Empty)
                throw new InvalidOperationException("Aztec finalized metadata requires sandbox mode and a projection owner.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                new AztecFinalizedBlockQuerySource(owner)));
        }

        if (configuration["CQL_FARCASTER_CAST_CATALOGUE_OWNER"] is string farcasterOwner)
        {
            if (!sandboxEnabled || !Guid.TryParseExact(farcasterOwner, "D", out var owner) || owner == Guid.Empty)
                throw new InvalidOperationException("Farcaster public casts require sandbox mode and a projection owner.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(new FarcasterCastQuerySource(owner)));
        }

        var zkPassOwner = configuration["CQL_ZKPASS_ATTESTATION_OWNER"];
        var zkPassIds = configuration["CQL_ZKPASS_ATTESTATION_IDS"];
        if (zkPassOwner != null || zkPassIds != null)
        {
            if (!sandboxEnabled || !Guid.TryParseExact(zkPassOwner, "D", out var owner) || zkPassIds == null)
                throw new InvalidOperationException("The zkPass attestation reader requires the owned teaching catalogue.");
            var ids = zkPassIds.Split(',');
            if (ids.Length != 3 || ids.Any(id => !Guid.TryParseExact(id, "D", out var key) || key.ToString("D") != id))
                throw new InvalidOperationException("The zkPass attestation reader requires three canonical teaching identities.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                new Providers.zkPassOASIS.ZkPassPublicAttestationQuerySource(owner, ids.Select(Guid.Parse).ToArray())));
        }

        var telegramOwner = configuration["CQL_TELEGRAM_POST_OWNER"];
        var telegramPostIds = configuration["CQL_TELEGRAM_POST_IDS"];
        if (telegramOwner != null || telegramPostIds != null)
        {
            if (!sandboxEnabled || !Guid.TryParseExact(telegramOwner, "D", out var owner) || telegramPostIds == null)
                throw new InvalidOperationException("The Telegram post reader requires the owned teaching catalogue.");
            var ids = telegramPostIds.Split(',');
            if (ids.Length != 3 || ids.Any(id => !Guid.TryParseExact(id, "D", out var key) || key.ToString("D") != id))
                throw new InvalidOperationException("The Telegram post reader requires three canonical teaching identities.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                new Providers.TelegramOASIS.TelegramPublicPostQuerySource(owner, ids.Select(Guid.Parse).ToArray())));
        }

        var alchemyOwner = configuration["CQL_ALCHEMY_NFT_OWNER"];
        var alchemyIds = configuration["CQL_ALCHEMY_NFT_IDS"];
        if (alchemyOwner != null || alchemyIds != null)
        {
            if (!sandboxEnabled || !Guid.TryParseExact(alchemyOwner, "D", out var owner) || alchemyIds == null)
                throw new InvalidOperationException("The Alchemy NFT reader requires the owned teaching catalogue.");
            var ids = alchemyIds.Split(',');
            if (ids.Length != 3 || ids.Any(id => !Guid.TryParseExact(id, "D", out var key) || key.ToString("D") != id))
                throw new InvalidOperationException("The Alchemy NFT reader requires three canonical teaching identities.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                new Providers.AlchemyOASIS.AlchemyPublicNftQuerySource(owner, ids.Select(Guid.Parse).ToArray())));
        }

        var web3Contract = configuration["CQL_WEB3CORE_OWNED_CONTRACT"];
        var web3Digest = configuration["CQL_WEB3CORE_OWNED_BYTECODE_SHA256"];
        var web3Ids = configuration["CQL_WEB3CORE_OWNED_IDS"];
        if (web3Contract != null || web3Digest != null || web3Ids != null)
        {
            if (!sandboxEnabled || web3Contract == null || web3Digest == null || web3Ids == null)
                throw new InvalidOperationException("The Web3Core reader requires its owned contract and bounded catalogue.");
            var ids = web3Ids.Split(',');
            if (ids.Length != 3 || ids.Any(id => !Guid.TryParseExact(id, "D", out var key) || key.ToString("D") != id))
                throw new InvalidOperationException("The Web3Core reader requires three canonical Holon IDs.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                new Providers.Web3CoreOASIS.Web3CoreSandboxQuerySource(web3Contract, web3Digest, ids.Select(Guid.Parse).ToArray())));
        }

        var faunaToken = configuration["CQL_FAUNA_OWNED_READ_TOKEN"];
        var faunaIds = configuration["CQL_FAUNA_OWNED_IDS"];
        if (faunaToken != null || faunaIds != null)
        {
            if (!sandboxEnabled || faunaToken == null || faunaIds == null)
                throw new InvalidOperationException("The owned Fauna reader requires sandbox mode and a bounded catalogue.");
            var ids = faunaIds.Split(',');
            if (ids.Length != 3 || ids.Any(id => !Guid.TryParseExact(id, "D", out var key) || key.ToString("D") != id))
                throw new InvalidOperationException("The owned Fauna reader requires three canonical Holon IDs.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                new Providers.FaunaOASIS.FaunaSandboxQuerySource(faunaToken, ids.Select(Guid.Parse).ToArray())));
        }

        var zkLoginOwner = configuration["CQL_SUI_ZKLOGIN_OWNER"];
        var zkLoginIds = configuration["CQL_SUI_ZKLOGIN_IDS"];
        if (zkLoginOwner != null || zkLoginIds != null)
        {
            if (!sandboxEnabled || !Guid.TryParseExact(zkLoginOwner, "D", out var owner) || zkLoginIds == null)
                throw new InvalidOperationException("The Sui zkLogin reader requires the owned teaching catalogue.");
            var ids = zkLoginIds.Split(',');
            if (ids.Length != 3 || ids.Any(id => !Guid.TryParseExact(id, "D", out var key) || key.ToString("D") != id))
                throw new InvalidOperationException("The Sui zkLogin reader requires three canonical teaching identities.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                new Providers.SuiZkLoginOASIS.SuiZkLoginPublicIssuerQuerySource(owner, ids.Select(Guid.Parse).ToArray())));
        }

        foreach (var (provider, prefix) in new[]
        {
            (ProviderType.AlgoliaOASIS, "CQL_ALGOLIA_DEMO"),
            (ProviderType.GoldskyOASIS, "CQL_GOLDSKY_TAIKO")
        })
        {
            var ownerValue = configuration[prefix + "_OWNER"];
            var keysValue = configuration[prefix + "_IDS"];
            if (ownerValue == null && keysValue == null)
                continue;
            if (!sandboxEnabled || !Guid.TryParseExact(ownerValue, "D", out var owner) || keysValue == null)
                throw new InvalidOperationException("The public index reader requires an owned teaching catalogue.");
            var keys = keysValue.Split(',');
            if (keys.Length != 3 || keys.Any(id => !Guid.TryParseExact(id, "D", out var key) || key.ToString("D") != id))
                throw new InvalidOperationException("The public index reader requires three canonical teaching identities.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                new PublicIndexSandboxQuerySource(provider, owner, keys.Select(Guid.Parse).ToArray())));
        }

        var loomVideoOwner = configuration["CQL_LOOM_PUBLIC_VIDEO_OWNER"];
        var loomVideoKeys = configuration["CQL_LOOM_PUBLIC_VIDEO_IDS"];
        if (loomVideoOwner != null || loomVideoKeys != null)
        {
            if (!sandboxEnabled || !Guid.TryParseExact(loomVideoOwner, "D", out var owner) || loomVideoKeys == null)
                throw new InvalidOperationException("The Loom public video reader requires an owned teaching catalogue.");
            var ids = loomVideoKeys.Split(',');
            if (ids.Length != 3 || ids.Any(id => !Guid.TryParseExact(id, "D", out var key) || key.ToString("D") != id))
                throw new InvalidOperationException("The Loom public video reader requires three canonical teaching identities.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                new LoomPublicVideoQuerySource(owner, ids.Select(Guid.Parse).ToArray())));
        }

        var azureBlobOwner = configuration["CQL_AZURE_BLOB_PUBLIC_OBJECT_OWNER"];
        var azureBlobKeys = configuration["CQL_AZURE_BLOB_PUBLIC_OBJECT_IDS"];
        if (azureBlobOwner != null || azureBlobKeys != null)
        {
            if (!sandboxEnabled || !Guid.TryParseExact(azureBlobOwner, "D", out var owner) || azureBlobKeys == null)
                throw new InvalidOperationException("The native Azure Blob object reader requires an owned teaching catalogue.");
            var ids = azureBlobKeys.Split(',');
            if (ids.Length != 3 || ids.Any(id => !Guid.TryParseExact(id, "D", out var key) || key.ToString("D") != id))
                throw new InvalidOperationException("The public Azure Blob reader requires three canonical teaching identities.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                new AzureBlobPublicMetadataQuerySource(owner, ids.Select(Guid.Parse).ToArray())));
        }

        var gcsOwner = configuration["CQL_GCS_PUBLIC_OBJECT_OWNER"];
        var gcsKeys = configuration["CQL_GCS_PUBLIC_OBJECT_IDS"];
        if (gcsOwner != null || gcsKeys != null)
        {
            if (!sandboxEnabled || !Guid.TryParseExact(gcsOwner, "D", out var owner) || gcsKeys == null)
                throw new InvalidOperationException("The native Google Cloud Storage object reader requires an owned teaching catalogue.");
            var ids = gcsKeys.Split(',');
            if (ids.Length != 3 || ids.Any(id => !Guid.TryParseExact(id, "D", out var key) || key.ToString("D") != id))
                throw new InvalidOperationException("The public Google Cloud Storage reader requires three canonical teaching identities.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                new GoogleCloudPublicObjectQuerySource(owner, ids.Select(Guid.Parse).ToArray())));
        }

        var reservoirOwner = configuration["CQL_RESERVOIR_OWNED_OWNER"];
        var reservoirContract = configuration["CQL_RESERVOIR_OWNED_CONTRACT"];
        var reservoirReader = configuration["CQL_RESERVOIR_OWNED_READER"];
        var reservoirIds = configuration["CQL_RESERVOIR_OWNED_IDS"];
        if (reservoirOwner != null || reservoirContract != null || reservoirReader != null || reservoirIds != null)
        {
            if (!sandboxEnabled || !Guid.TryParseExact(reservoirOwner, "D", out var owner) || reservoirIds == null)
                throw new InvalidOperationException("The preserved Reservoir index requires an owned teaching catalogue.");
            var ids = reservoirIds.Split(',');
            if (ids.Length != 3 || ids.Any(id => !Guid.TryParseExact(id, "D", out var key) || key.ToString("D") != id))
                throw new InvalidOperationException("The archived Reservoir reader requires three canonical teaching identities.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                new ReservoirSandboxQuerySource(owner, reservoirContract, reservoirReader, ids.Select(Guid.Parse).ToArray())));
        }

        var tigrisOwner = configuration["CQL_TIGRIS_PUBLIC_OBJECT_OWNER"];
        var tigrisKeys = configuration["CQL_TIGRIS_PUBLIC_OBJECT_IDS"];
        if (tigrisOwner != null || tigrisKeys != null)
        {
            if (!sandboxEnabled || !Guid.TryParseExact(tigrisOwner, "D", out var owner) || tigrisKeys == null)
                throw new InvalidOperationException("The native Tigris object reader requires an owned teaching catalogue.");
            var ids = tigrisKeys.Split(',');
            if (ids.Length != 3 || ids.Any(id => !Guid.TryParseExact(id, "D", out var key) || key.ToString("D") != id))
                throw new InvalidOperationException("The public Tigris reader requires three canonical teaching identities.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                new TigrisPublicObjectQuerySource(owner, ids.Select(Guid.Parse).ToArray())));
        }

        var functionsOwner = configuration["CQL_CHAINLINK_FUNCTIONS_OWNER"];
        var functionsIds = configuration["CQL_CHAINLINK_FUNCTIONS_IDS"];
        if (functionsOwner != null || functionsIds != null)
        {
            if (!sandboxEnabled || !Guid.TryParseExact(functionsOwner, "D", out var owner) || functionsIds == null)
                throw new InvalidOperationException("The Functions Router reader requires the owned teaching catalogue.");
            var ids = functionsIds.Split(',');
            if (ids.Length != 3 || ids.Any(id => !Guid.TryParseExact(id, "D", out var key) || key.ToString("D") != id))
                throw new InvalidOperationException("The Functions Router reader requires three canonical teaching identities.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                new Providers.ChainlinkFunctionsOASIS.ChainlinkFunctionsSandboxQuerySource(owner, ids.Select(Guid.Parse).ToArray())));
        }

        var polybaseToken = configuration["CQL_POLYBASE_OWNED_READ_TOKEN"];
        var polybaseIds = configuration["CQL_POLYBASE_OWNED_IDS"];
        if (polybaseToken != null || polybaseIds != null)
        {
            if (!sandboxEnabled || polybaseToken == null || polybaseIds == null)
                throw new InvalidOperationException("The owned Polybase reader requires sandbox mode and a bounded catalogue.");
            var ids = polybaseIds.Split(',');
            if (ids.Length != 3 || ids.Any(id => !Guid.TryParseExact(id, "D", out var key) || key.ToString("D") != id))
                throw new InvalidOperationException("The owned Polybase reader requires three canonical Holon IDs.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                new Providers.PolybaseOASIS.PolybaseSandboxQuerySource(polybaseToken, ids.Select(Guid.Parse).ToArray())));
        }

        var onionOrigin = configuration["CQL_ONION_OWNED_ORIGIN"];
        var onionReader = configuration["CQL_ONION_OWNED_READ_TOKEN"];
        var onionKey = configuration["CQL_ONION_OWNED_RECORD_KEY"];
        var onionIds = configuration["CQL_ONION_OWNED_IDS"];
        if (onionOrigin != null || onionReader != null || onionKey != null || onionIds != null)
        {
            if (!sandboxEnabled || onionOrigin == null || onionReader == null || onionKey == null || onionIds == null)
                throw new InvalidOperationException("The isolated Onion reader requires an exact Tor teaching catalogue.");
            var ids = onionIds.Split(',');
            if (ids.Length != 3 || ids.Any(id => !Guid.TryParseExact(id, "D", out var parsed) || parsed.ToString("D") != id))
                throw new InvalidOperationException("The Onion reader requires three canonical Holon IDs.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                new Providers.ONION_Protocol.OnionSandboxQuerySource(
                    onionOrigin, onionReader, Convert.FromBase64String(onionKey), ids.Select(Guid.Parse).ToArray())));
        }

        if (configuration["CQL_LOOM_BASECHAIN_OWNED_HEADERS"] is string loomHeaders)
        {
            if (!sandboxEnabled || loomHeaders.Length > 2048 ||
                !Guid.TryParseExact(configuration["CQL_LOOM_BASECHAIN_OWNED_OWNER"], "D", out var owner) ||
                owner == Guid.Empty)
                throw new InvalidOperationException("The owned Loom Basechain reader requires sandbox mode and a bounded catalogue.");
            var catalogue = System.Text.Json.JsonSerializer.Deserialize<LoomBasechainSandboxQuerySource.NativeHeader[]>(
                loomHeaders, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                new LoomBasechainSandboxQuerySource(owner, catalogue)));
        }

        var flyPostgresReader = configuration["CQL_FLY_POSTGRES_OWNED_READ_PASSWORD"];
        if (flyPostgresReader != null)
        {
            if (!sandboxEnabled || flyPostgresReader.Length != 64 || flyPostgresReader.Any(c => !char.IsAsciiHexDigitLower(c)))
                throw new InvalidOperationException("The owned Fly.io Postgres reader requires sandbox mode and a restricted database password.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                Providers.FlyIOOASIS.FlyIOOASIS.ForOwnedSandboxQueries(flyPostgresReader)));
        }

        var xataHostname = configuration["CQL_XATA_OWNED_HOSTNAME"];
        var xataReader = configuration["CQL_XATA_OWNED_READER"];
        var xataBranch = configuration["CQL_XATA_OWNED_BRANCH_MARKER"];
        var xataDatabase = configuration["CQL_XATA_OWNED_DATABASE"];
        if (xataHostname != null || xataReader != null || xataBranch != null || xataDatabase != null)
        {
            if (!sandboxEnabled || xataHostname == null || xataReader == null || xataDatabase == null ||
                !Guid.TryParseExact(xataBranch, "D", out var marker))
                throw new InvalidOperationException("The Xata Postgres query source requires an owned branch fixture.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                new XataPostgresSandboxQuerySource(xataHostname, xataDatabase, xataReader, marker)));
        }

        var neonPassword = configuration["CQL_NEON_OWNED_READER"];
        var neonTimeline = configuration["CQL_NEON_OWNED_TIMELINE"];
        if (neonPassword != null || neonTimeline != null)
        {
            if (!sandboxEnabled || neonPassword == null || neonTimeline == null ||
                !Guid.TryParseExact(neonTimeline, "N", out var timeline) || timeline.ToString("N") != neonTimeline)
                throw new InvalidOperationException("The owned Neon reader requires sandbox mode and the native timeline.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                Providers.NeonOASIS.NeonOASIS.ForOwnedSandboxQueries(neonPassword, neonTimeline)));
        }

        var ceramicToken = configuration["CQL_CERAMIC_OWNED_READ_TOKEN"];
        var ceramicIds = configuration["CQL_CERAMIC_OWNED_IDS"];
        if (ceramicToken != null || ceramicIds != null)
        {
            if (!sandboxEnabled || ceramicToken == null || ceramicIds == null)
                throw new InvalidOperationException("The owned Ceramic reader requires sandbox mode and a bounded catalogue.");
            var ids = ceramicIds.Split(',');
            if (ids.Length != 3 || ids.Any(id => !Guid.TryParseExact(id, "D", out var key) || key.ToString("D") != id))
                throw new InvalidOperationException("The owned Ceramic reader requires three canonical Holon IDs.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                new Providers.CeramicOASIS.CeramicSandboxQuerySource(ceramicToken, ids.Select(Guid.Parse).ToArray())));
        }

        var netlifyToken = configuration["CQL_NETLIFY_BLOBS_OWNED_READ_TOKEN"];
        var netlifyIds = configuration["CQL_NETLIFY_BLOBS_OWNED_IDS"];
        if (netlifyToken != null || netlifyIds != null)
        {
            if (!sandboxEnabled || netlifyToken == null || netlifyIds == null)
                throw new InvalidOperationException("The owned Netlify Blobs reader requires sandbox mode and a bounded catalogue.");
            var ids = netlifyIds.Split(',');
            if (ids.Length != 3 || ids.Any(id => !Guid.TryParseExact(id, "D", out var key) || key.ToString("D") != id))
                throw new InvalidOperationException("The owned Netlify Blobs reader requires three canonical Holon IDs.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                new Providers.NetlifyBlobsOASIS.NetlifyBlobsSandboxQuerySource(netlifyToken, ids.Select(Guid.Parse).ToArray())));
        }

        var fastlyToken = configuration["CQL_FASTLY_OWNED_READ_TOKEN"];
        var fastlyIds = configuration["CQL_FASTLY_OWNED_IDS"];
        if (fastlyToken != null || fastlyIds != null)
        {
            if (!sandboxEnabled || fastlyToken == null || fastlyIds == null)
                throw new InvalidOperationException("The owned Fastly reader requires sandbox mode and a bounded catalogue.");
            var ids = fastlyIds.Split(',');
            if (ids.Length != 3 || ids.Any(id => !Guid.TryParseExact(id, "D", out var key) || key.ToString("D") != id))
                throw new InvalidOperationException("The owned Fastly reader requires three canonical Holon IDs.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                new Providers.FastlyOASIS.FastlySandboxQuerySource(fastlyToken, ids.Select(Guid.Parse).ToArray())));
        }

        var workersToken = configuration["CQL_WORKERS_KV_OWNED_READ_TOKEN"];
        var workersIds = configuration["CQL_WORKERS_KV_OWNED_IDS"];
        if (workersToken != null || workersIds != null)
        {
            if (!sandboxEnabled || workersToken == null || workersIds == null)
                throw new InvalidOperationException("The owned Workers KV reader requires sandbox mode and a bounded catalogue.");
            var ids = workersIds.Split(',');
            if (ids.Length != 3 || ids.Any(id => !Guid.TryParseExact(id, "D", out var key) || key.ToString("D") != id))
                throw new InvalidOperationException("The owned Workers KV reader requires three canonical Holon IDs.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                new Providers.CloudflareOASIS.WorkersKvSandboxQuerySource(workersToken, ids.Select(Guid.Parse).ToArray())));
        }

        var pineToken = configuration["CQL_PINECONE_OWNED_READ_TOKEN"];
        var pineIds = configuration["CQL_PINECONE_OWNED_IDS"];
        if (pineToken != null || pineIds != null)
        {
            if (!sandboxEnabled || pineToken == null || pineIds == null)
                throw new InvalidOperationException("The owned Pinecone reader requires sandbox mode and a bounded catalogue.");
            var ids = pineIds.Split(',');
            if (ids.Length != 3 || ids.Any(id => !Guid.TryParseExact(id, "D", out var key) || key.ToString("D") != id))
                throw new InvalidOperationException("The owned Pinecone reader requires three canonical Holon IDs.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                new Providers.PineconeOASIS.PineconeSandboxQuerySource(pineToken, ids.Select(Guid.Parse).ToArray())));
        }

        var denoToken = configuration["CQL_DENO_OWNED_READ_TOKEN"];
        var denoIds = configuration["CQL_DENO_OWNED_IDS"];
        if (denoToken != null || denoIds != null)
        {
            if (!sandboxEnabled || denoToken == null || denoIds == null)
                throw new InvalidOperationException("The owned Deno KV reader requires sandbox mode and a restricted catalogue.");
            var ids = denoIds.Split(',');
            if (ids.Length != 3 || ids.Any(id => !Guid.TryParseExact(id, "D", out var key) || key.ToString("D") != id))
                throw new InvalidOperationException("The owned Deno KV reader requires three canonical Holon IDs.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                new Providers.DenoDeployOASIS.DenoKvSandboxQuerySource(denoToken, ids.Select(Guid.Parse).ToArray())));
        }

        var tableland = configuration["CQL_TABLELAND_OWNED_TABLE"];
        var tablelandIds = configuration["CQL_TABLELAND_OWNED_IDS"];
        if (tableland != null || tablelandIds != null)
        {
            if (!sandboxEnabled || tableland == null || tablelandIds == null)
                throw new InvalidOperationException("The owned Tableland reader requires sandbox mode and a bounded catalogue.");
            var ids = tablelandIds.Split(',');
            if (ids.Length != 3 || ids.Any(id => !Guid.TryParseExact(id, "D", out var key) || key.ToString("D") != id))
                throw new InvalidOperationException("The owned Tableland reader requires three canonical Holon IDs.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                new Providers.TablelandOASIS.TablelandSandboxQuerySource(tableland, ids.Select(Guid.Parse).ToArray())));
        }

        if (configuration["CQL_TEMPORAL_LOCAL_RUNS"] is string temporalRuns)
        {
            if (!sandboxEnabled || temporalRuns.Length > 512 ||
                !Guid.TryParseExact(configuration["CQL_TEMPORAL_LOCAL_OWNER"], "D", out var temporalOwner) ||
                temporalOwner == Guid.Empty)
                throw new InvalidOperationException("Explicit sandbox mode and an owned Temporal workflow catalogue are required.");
            var temporalCatalogue = System.Text.Json.JsonSerializer.Deserialize<System.Collections.Generic.Dictionary<Guid, Guid>>(temporalRuns);
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                NextGenSoftware.OASIS.API.Providers.TemporalOASIS.TemporalOASIS.ForOwnedSandboxQueries(temporalCatalogue, temporalOwner)));
        }

        var tron = configuration["CQL_TRON_PUBLIC_HEADER_QUERY_SOURCE_JSON"];
        var tronKey = configuration["COSMIC_TRON_PUBLIC_READER_KEY"];
        var ownedTron = configuration["CQL_TRON_OWNED_HEADER_SOURCE_JSON"];
        if (ownedTron != null)
        {
            if (!sandboxEnabled || tron != null || tronKey != null || string.IsNullOrWhiteSpace(ownedTron))
                throw new InvalidOperationException("The owned Java-Tron catalogue requires sandbox mode and an exclusive profile.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                TronPublicHeaderMetadataSource.FromOwnedSandboxJson(ownedTron)));
        }
        if (tron != null || tronKey != null)
        {
            if (!sandboxEnabled || string.IsNullOrWhiteSpace(tron) || string.IsNullOrWhiteSpace(tronKey))
                throw new InvalidOperationException("TRON public header queries require sandbox mode, an explicit catalogue and a separate dedicated reader key.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                TronPublicHeaderMetadataSource.FromAuthenticatedJson(tron, tronKey)));
        }

        var ronin = configuration["CQL_RONIN_PUBLIC_SOURCE_JSON"];
        if (ronin != null)
        {
            if (!sandboxEnabled || string.IsNullOrWhiteSpace(ronin))
                throw new InvalidOperationException("Ronin public account queries require sandbox mode and an explicit catalogue.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                Providers.RoninOASIS.RoninPublicAccountMetadataSource.FromJson(ronin)));
        }

        var immutable = configuration["CQL_IMMUTABLE_ZKEVM_PUBLIC_SOURCE_JSON"];
        if (immutable != null)
        {
            if (!sandboxEnabled || string.IsNullOrWhiteSpace(immutable))
                throw new InvalidOperationException("Immutable zkEVM public account queries require sandbox mode and an explicit catalogue.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                Providers.ImmutableZkEVMOASIS.ImmutableZkEVMPublicAccountMetadataSource.FromJson(immutable)));
        }

        var flow = configuration["CQL_FLOW_PUBLIC_SOURCE_JSON"];
        if (flow != null)
        {
            if (!sandboxEnabled || string.IsNullOrWhiteSpace(flow))
                throw new InvalidOperationException("Flow sealed header queries require sandbox mode and an explicit catalogue.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                Providers.FlowOASIS.FlowSealedHeaderQuerySource.FromJson(flow)));
        }

        var eas = configuration["CQL_EAS_PUBLIC_SOURCE_JSON"];
        if (eas != null)
        {
            if (!sandboxEnabled || string.IsNullOrWhiteSpace(eas))
                throw new InvalidOperationException("EAS attestation metadata queries require sandbox mode and an explicit catalogue.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                Providers.EASOASIS.EasAttestationQuerySource.FromJson(eas)));
        }

        var sign = configuration["CQL_SIGN_PUBLIC_SOURCE_JSON"];
        if (sign != null)
        {
            if (!sandboxEnabled || string.IsNullOrWhiteSpace(sign))
                throw new InvalidOperationException("Sign attestation metadata queries require sandbox mode and an explicit catalogue.");
            services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(
                Providers.SignProtocolOASIS.SignAttestationQuerySource.FromJson(sign)));
        }

        var waku = configuration["CQL_WAKU_STORE_QUERY_SOURCE_JSON"];
        if (sandboxEnabled && waku != null)
            services.AddSingleton<CqlReadSourceProfile>(_ =>
                new CqlReadSourceProfile(WakuStoreQueryConfiguration.CreateSource(waku)));

        Register(services, configuration["CQL_DISCORD_PUBLIC_GUILD_QUERY_SOURCE_OWNER"], "Discord",
            DiscordPublicGuildQuerySource.ForReviewedTeachingCatalogue);
        Register(services, configuration["CQL_LIVEPEER_ORCHESTRATOR_QUERY_SOURCE_OWNER"], "Livepeer",
            LivepeerOrchestratorQuerySource.ForReviewedTeachingCatalogue);
        Register(services, configuration["CQL_PINATA_PUBLIC_BLOCK_QUERY_SOURCE_OWNER"], "Pinata",
            owner => new PinataPublicBlockQuerySource(owner));
        Register(services, configuration["CQL_PUSH_PUBLIC_CHANNEL_QUERY_SOURCE_OWNER"], "Push Protocol",
            owner => new PushProtocolPublicChannelQuerySource(owner));
        Register(services, configuration["CQL_LAYERZERO_V1_ENDPOINT_QUERY_SOURCE_OWNER"], "LayerZero v1",
            owner => new LayerZeroV1EndpointQuerySource(owner));
        Register(services, configuration["CQL_WORLD_ID_PROTOCOL_QUERY_SOURCE_OWNER"], "World ID v4",
            owner => new WorldIdProtocolQuerySource(owner));
        Register(services, configuration["CQL_RECLAIM_VERIFIER_QUERY_SOURCE_OWNER"], "Reclaim",
            owner => new ReclaimVerifierQuerySource(owner));
        Register(services, configuration["CQL_THE_GRAPH_STUDIO_QUERY_SOURCE_OWNER"], "The Graph Studio",
            owner => new TheGraphStudioStatusQuerySource(owner));
        Register(services, configuration["CQL_OPENVINO_MODEL_QUERY_SOURCE_OWNER"], "Owned OpenVINO model version",
            OpenVinoVersionQuerySource.ForReviewedTeachingCatalogue);
        Register(services, configuration["CQL_SEEDS_SETTINGS_QUERY_SOURCE_OWNER"], "SEEDS public setting",
            SeedsSettingsQuerySource.ForReviewedTeachingCatalogue);
        Register(services, configuration["CQL_POLYGON_ID_SCHEMA_QUERY_SOURCE_OWNER"], "Polygon ID public schema",
            PolygonIdSchemaQuerySource.ForReviewedTeachingCatalogue);
        Register(services, configuration["CQL_SANDBOX_CONTRACT_QUERY_SOURCE_OWNER"], "Sandbox public contract",
            SandboxContractQuerySource.ForReviewedTeachingCatalogue);
        var goMapOwner = configuration["CQL_GOMAP_ROUTE_QUERY_SOURCE_OWNER"];
        if (goMapOwner != null)
        {
            var originText = configuration["CQL_GOMAP_ROUTE_QUERY_SOURCE_ORIGIN"];
            if (!Uri.TryCreate(originText, UriKind.Absolute, out var origin) || origin.Scheme != Uri.UriSchemeHttps ||
                origin.UserInfo.Length != 0 || origin.AbsolutePath != "/" || origin.Query.Length != 0 ||
                origin.Fragment.Length != 0 || origin.IdnHost.TrimEnd('.').ToLowerInvariant() is
                    "router.project-osrm.org" or "routing.openstreetmap.de")
                throw new InvalidOperationException("Hosted GOMap CQL requires a dedicated HTTPS routing origin.");

            Register(services, goMapOwner, "Fixed public GOMap route",
                owner => GOMapRouteQuerySource.ForHostedTeachingCatalogue(owner, origin));
        }
        Register(services, configuration["CQL_MAPLIBRE_STYLE_QUERY_SOURCE_OWNER"], "MapLibre demo style",
            MapLibreStyleQuerySource.ForReviewedTeachingCatalogue);
        Register(services, configuration["CQL_CIVIC_NETWORK_QUERY_SOURCE_OWNER"], "Civic public network",
            CivicNetworkQuerySource.ForReviewedTeachingCatalogue);
        Register(services, configuration["CQL_HOLONYM_ATTESTATION_QUERY_SOURCE_OWNER"], "Human ID attestation index",
            HolonymAttestationQuerySource.ForReviewedTeachingCatalogue);
        Register(services, configuration["CQL_SELF_PROTOCOL_REGISTRY_QUERY_SOURCE_OWNER"], "Self Protocol registry",
            SelfProtocolRegistryQuerySource.ForReviewedTeachingCatalogue);
        Register(services, configuration["CQL_SUBQUERY_DICTIONARY_QUERY_SOURCE_OWNER"], "SubQuery dictionary",
            SubqueryDictionaryBlockQuerySource.ForReviewedTeachingCatalogue);
        Register(services, configuration["CQL_DECENTRALAND_SCENE_QUERY_SOURCE_OWNER"], "Decentraland",
            owner => new DecentralandSceneQuerySource(owner));
    }

    private static void Register(IServiceCollection services, string ownerText, string provider,
        Func<Guid, IOASISStorageProvider> create)
    {
        if (ownerText == null) return;
        if (!Guid.TryParseExact(ownerText, "D", out var owner) || owner == Guid.Empty || owner.ToString("D") != ownerText)
            throw new InvalidOperationException($"{provider} CQL requires a canonical teaching source owner.");

        services.AddSingleton<CqlReadSourceProfile>(_ => new CqlReadSourceProfile(create(owner)));
    }
}
