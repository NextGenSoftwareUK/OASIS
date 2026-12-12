using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using TimescaleReader = NextGenSoftware.OASIS.API.Providers.TimescaleDBOASIS.TimescaleDBOASIS;
using NextGenSoftware.OASIS.API.Core.Queries;
using Npgsql;

namespace NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS.IntegrationTests;

/// <summary>
/// Native data import against a disposable local PostgreSQL (OASIS_PG_NATIVE_IMPORT_PASSWORD, user postgres on
/// 127.0.0.1:15432). Creates its own database and drops it afterwards.
/// </summary>
[TestClass]
[DoNotParallelize]
public class PostgreSqlNativeDataImportTests
{
    private static readonly string? Password = Environment.GetEnvironmentVariable("OASIS_PG_NATIVE_IMPORT_PASSWORD");
    private readonly string _database = "oasis_native_import_" + Guid.NewGuid().ToString("N");

    private NativeConnection Connection(string? password = null) => new()
    {
        ["host"] = "127.0.0.1", ["port"] = "15432", ["database"] = _database, ["username"] = "postgres",
        ["password"] = password ?? Password!, ["sslMode"] = "disable"
    };

    private static async Task Execute(string database, string sql)
    {
        await using var connection = new NpgsqlConnection(
            $"Host=127.0.0.1;Port=15432;Database={database};Username=postgres;Password={Password};Pooling=false");
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    [TestMethod]
    public async Task ImportsAnotherApplicationsTablesWithoutWritingToThem()
    {
        if (string.IsNullOrEmpty(Password)) Assert.Inconclusive("No disposable PostgreSQL configured.");
        await Execute("postgres", $"CREATE DATABASE {_database}");
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            await Execute(_database,
                "CREATE TABLE customers (id int PRIMARY KEY, name text, balance numeric(20,4), tags text[], profile jsonb, joined timestamptz, active boolean, rank smallint, photo bytea);" +
                "INSERT INTO customers VALUES (1,'Ada',1234567890123.4567,ARRAY['a','b'],'{\"city\":\"London\"}','2026-01-02T03:04:05Z',true,7,'\\x0102')," +
                "(2,'Bo',NULL,NULL,NULL,NULL,false,NULL,NULL),(10,'Cy',0,'{}','[]','2026-01-02T03:04:05Z',true,1,NULL);" +
                "CREATE TABLE \"Order Lines\" (\"order\" int, line text, at timestamptz, qty bigint, PRIMARY KEY (\"order\", line, at) INCLUDE (qty));" +
                "INSERT INTO \"Order Lines\" VALUES (1,'a','2026-01-01T00:00:00Z',1),(1,'b','2026-01-01T00:00:00Z',2),(2,'a','2026-01-01T00:00:00.123456Z',3);" +
                "CREATE TABLE loose (note text); CREATE TABLE oasis_holons (id int PRIMARY KEY); ANALYZE;");

            var timescale = Environment.GetEnvironmentVariable("OASIS_PG_NATIVE_IMPORT_TIMESCALE") == "1";
            if (timescale)
            {
                // A hypertable keeps its rows in chunk tables of another schema; the parent must still page them all.
                await Execute(_database, "CREATE EXTENSION IF NOT EXISTS timescaledb; CREATE TABLE readings (at timestamptz, device int, value double precision, PRIMARY KEY (at, device));");
                await Execute(_database, "SELECT create_hypertable('readings', 'at', chunk_time_interval => INTERVAL '1 day')");
                await Execute(_database, "INSERT INTO readings VALUES ('2026-01-01T00:00:00Z',1,1.5),('2026-01-03T00:00:00Z',1,2.5),('2026-01-05T00:00:00Z',2,3.5)");
            }

            // OASIS_PG_NATIVE_IMPORT_PRODUCT selects a provider that inherits this reader.
            var product = timescale ? "TimescaleDB" : Environment.GetEnvironmentVariable("OASIS_PG_NATIVE_IMPORT_PRODUCT") ?? "PostgreSQL";
            PostgreSQLOASIS reader = product switch
            {
                "TimescaleDB" => new TimescaleReader("Host=reader.invalid"),
                "Neon" => new global::NextGenSoftware.OASIS.API.Providers.NeonOASIS.NeonOASIS("Host=reader.invalid"),
                "Nile" => new global::NextGenSoftware.OASIS.API.Providers.NileOASIS.NileOASIS("Host=reader.invalid"),
                "FlyIO" => new global::NextGenSoftware.OASIS.API.Providers.FlyIOOASIS.FlyIOOASIS("Host=reader.invalid"),
                "PostgreSQL" => new PostgreSQLOASIS("Host=reader.invalid"),
                _ => throw new InvalidOperationException("Unknown product " + product)
            };
            Assert.AreEqual(product + "OASIS", reader.NativeDataProviderType.ToString());
            var sources = await reader.ListNativeDataSourcesAsync(Connection());
            Assert.IsFalse(sources.IsError, sources.Message);
            CollectionAssert.AreEquivalent(timescale ? new[] { "customers", "Order Lines", "readings" } : new[] { "customers", "Order Lines" }, sources.Result.Select(source => source.Name).ToArray());
            Assert.AreEqual(3, sources.Result.Single(source => source.Name == "customers").EstimatedRecordCount);

            foreach (var (table, expected) in new[] { ("customers", 3), ("Order Lines", 3) })
            {
                var records = new List<NativeRecord>();
                string token = null!;
                do
                {
                    var page = await reader.ReadNativeRecordsAsync(table, token, 1, Connection());
                    Assert.IsFalse(page.IsError, page.Message);
                    Assert.AreEqual(1, page.Result.Records.Count);
                    records.AddRange(page.Result.Records);
                    token = page.Result.ContinuationToken;
                } while (token != null);
                Assert.AreEqual(expected, records.Select(record => record.NativeKey).Distinct().Count());
                Assert.IsTrue(records.SelectMany(record => record.Fields.Values).All(NativeRecord.IsSupportedValue));
                if (table != "customers") continue;
                var ada = records[0].Fields;
                Assert.AreEqual(1, ada["id"]);
                Assert.AreEqual(1234567890123.4567m, ada["balance"]);
                Assert.AreEqual("{a,b}", ada["tags"]);
                StringAssert.Contains((string)ada["profile"], "London");
                Assert.AreEqual(new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc), ada["joined"]);
                Assert.AreEqual(7, ada["rank"]);
                Assert.AreEqual("AQI=", ada["photo"]);
                Assert.IsNull(records[1].Fields["balance"]);
                Assert.AreEqual("[\"10\"]", records[2].NativeKey);
            }

            if (timescale)
            {
                var first = await reader.ReadNativeRecordsAsync("readings", null!, 2, Connection());
                Assert.IsFalse(first.IsError, first.Message);
                var rest = await reader.ReadNativeRecordsAsync("readings", first.Result.ContinuationToken, 2, Connection());
                Assert.IsFalse(rest.IsError, rest.Message);
                CollectionAssert.AreEqual(new object[] { 1.5, 2.5, 3.5 },
                    first.Result.Records.Concat(rest.Result.Records).Select(record => record.Fields["value"]).ToArray());
                Assert.IsNull(rest.Result.ContinuationToken);
            }

            var virtualReader = (INativeDataQueryProvider)reader;
            var query = await virtualReader.QueryNativeRecordsAsync("Order Lines",
                new[] { new KeyValuePair<string, object>("order", 2), new KeyValuePair<string, object>("line", "a") },
                new[] { "qty" }, 1, Connection());
            var imported = await reader.ReadNativeRecordsAsync("Order Lines", null!, 3, Connection());
            Assert.IsFalse(query.IsError, query.Message);
            Assert.IsFalse(imported.IsError, imported.Message);
            var virtualRow = query.Result.Single();
            Assert.AreEqual(imported.Result.Records[2].NativeKey, virtualRow.NativeKey);
            Assert.AreEqual(3L, virtualRow.Fields["qty"]);
            Assert.AreEqual(1, virtualRow.Fields.Count);

            var casing = await virtualReader.QueryNativePredicateRecordsAsync("customers",
                new[] { new NativeRecordFilter("name", CosmicQueryComparisonOperator.NotEqual, "Ada") },
                new[] { "name" }, 1, Connection());
            Assert.IsFalse(casing.IsError, casing.Message);
            Assert.AreEqual("Bo", casing.Result.Single().Fields["name"]);

            var snapshotReader = (INativeDataSnapshotQueryProvider)reader;
            var snapshot = await snapshotReader.QueryNativeSnapshotRecordsAsync("Order Lines",
                Array.Empty<NativeRecordFilter>(), new[] { "line", "qty" }, 2, Connection());
            Assert.IsFalse(snapshot.IsError, snapshot.Message);
            Assert.IsTrue(snapshot.IsLoaded);
            Assert.IsFalse(snapshot.IsSaved);
            CollectionAssert.AreEqual(imported.Result.Records.Take(2).Select(record => record.NativeKey).ToArray(),
                snapshot.Result.Select(record => record.NativeKey).ToArray());
            CollectionAssert.AreEqual(new[] { 1L, 2L }, snapshot.Result.Select(record => (long)record.Fields["qty"]).ToArray());
            Assert.IsTrue(snapshot.Result.All(record => record.Fields.Count == 2));

            var selectedSnapshot = await snapshotReader.QueryNativeSnapshotRecordsAsync("Order Lines",
                new[] { new NativeRecordFilter("order", CosmicQueryComparisonOperator.Equal, 2) },
                new[] { "qty" }, 200, Connection());
            Assert.IsFalse(selectedSnapshot.IsError, selectedSnapshot.Message);
            Assert.AreEqual(virtualRow.NativeKey, selectedSnapshot.Result.Single().NativeKey);
            var overLimit = await snapshotReader.QueryNativeSnapshotRecordsAsync("Order Lines",
                Array.Empty<NativeRecordFilter>(), new[] { "qty" }, 201, Connection());
            Assert.AreEqual("NATIVE_QUERY_INVALID", overLimit.ErrorCode);
            var ordinaryUnfiltered = await snapshotReader.QueryNativePredicateRecordsAsync("Order Lines",
                Array.Empty<NativeRecordFilter>(), new[] { "qty" }, 2, Connection());
            Assert.AreEqual("NATIVE_QUERY_INVALID", ordinaryUnfiltered.ErrorCode);

            var projector = (INativeDataProjectionQueryProvider)reader;
            var projected = await projector.QueryNativeProjectionRecordsAsync("customers",
                new[] { new NativeRecordFilter("id", CosmicQueryComparisonOperator.Equal, 2) },
                new[] { new NativeProjectionColumn("name", "customer", typeof(string)),
                        new NativeProjectionColumn("name", "label", typeof(string)),
                        new NativeProjectionColumn("rank", "optionalRank", typeof(int), nullable: true) }, 1, Connection());
            Assert.IsFalse(projected.IsError, projected.Message);
            var row = projected.Result.Single();
            Assert.AreEqual("[\"2\"]", row.NativeKey);
            Assert.AreEqual("Bo", row.Cells[0].Value);
            Assert.AreEqual("Bo", row.Cells[1].Value);
            Assert.AreEqual(NativeProjectionValueState.Null, row.Cells[2].State);
            var identities = await projector.QueryNativeProjectionRecordsAsync("Order Lines", Array.Empty<NativeRecordFilter>(),
                Array.Empty<NativeProjectionColumn>(), 1, Connection());
            Assert.IsFalse(identities.IsError, identities.Message);
            Assert.AreEqual(imported.Result.Records[0].NativeKey, identities.Result.Single().NativeKey);
            Assert.AreEqual(0, identities.Result.Single().Cells.Count);
            var wrongDomain = await projector.QueryNativeProjectionRecordsAsync("customers",
                new[] { new NativeRecordFilter("id", CosmicQueryComparisonOperator.Equal, 999) },
                new[] { new NativeProjectionColumn("name", "invalid", typeof(bool)) }, 1, Connection());
            Assert.AreEqual("NATIVE_PROJECTION_QUERY_INVALID", wrongDomain.ErrorCode);
            Assert.IsNull(wrongDomain.Result);

            var limited = Connection();
            limited["tables"] = "customers";
            var foreignTable = await virtualReader.QueryNativeRecordsAsync("Order Lines", "line", "a",
                new[] { "qty" }, 1, limited);
            Assert.AreEqual("NATIVE_QUERY_INVALID", foreignTable.ErrorCode);
            var foreignSnapshot = await snapshotReader.QueryNativeSnapshotRecordsAsync("Order Lines",
                Array.Empty<NativeRecordFilter>(), new[] { "qty" }, 2, limited);
            Assert.AreEqual("NATIVE_QUERY_INVALID", foreignSnapshot.ErrorCode);
            var mismatched = await virtualReader.QueryNativeRecordsAsync("customers", "id", "1",
                new[] { "name" }, 1, Connection());
            Assert.AreEqual("NATIVE_QUERY_INVALID", mismatched.ErrorCode);

            foreach (var refusedTable in new[] { "loose", "oasis_holons", "missing" })
                Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", (await reader.ReadNativeRecordsAsync(refusedTable, null!, 5, Connection())).ErrorCode);

            var wrong = await reader.ListNativeDataSourcesAsync(Connection("not-the-password-123"));
            Assert.IsTrue(wrong.IsError);
            Assert.IsFalse(wrong.Message.Contains("not-the-password-123"));

            var unknown = Connection();
            unknown["options"] = "-c x=y";
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync(unknown)).ErrorCode);
            var socket = Connection();
            socket["host"] = "/var/run/postgresql";
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync(socket)).ErrorCode);
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync()).ErrorCode);
            Assert.AreEqual($"postgresql://127.0.0.1:15432/{_database}/public", reader.DescribeNativeConnection(Connection()));

            await Execute(_database,
                "CREATE TABLE scalar_shape (tenant text, id uuid, label varchar(40), enabled boolean NOT NULL, " +
                "rank smallint, received_seq bigint, PRIMARY KEY (tenant,id));");
            var schemaProvider = (INativeDataSchemaProvider)reader;
            var discovered = await schemaProvider.DiscoverNativeSchemaAsync("scalar_shape", Connection());
            Assert.IsFalse(discovered.IsError, discovered.Message);
            var shape = discovered.Result;
            Assert.AreEqual(reader.NativeDataProviderType, shape.Provider);
            Assert.AreEqual(NativeDataSchemaEvidence.Declared, shape.Evidence);
            Assert.AreEqual(0, shape.SampledRecords);
            Assert.AreEqual($"postgresql://127.0.0.1:15432/{_database}/public", shape.ConnectionIdentity);
            Assert.AreEqual(6, shape.Fields.Count);
            var byName = shape.Fields.ToDictionary(field => field.Name);
            Assert.AreEqual(typeof(Guid), byName["id"].ValueType);
            Assert.IsTrue(byName["id"].IsPrimaryKey);
            Assert.IsTrue(byName["tenant"].IsPrimaryKey);
            Assert.IsFalse(byName["tenant"].Nullable);
            Assert.AreEqual(typeof(string), byName["label"].ValueType);
            Assert.IsTrue(byName["label"].Nullable);
            Assert.AreEqual(typeof(bool), byName["enabled"].ValueType);
            Assert.IsFalse(byName["enabled"].Nullable);
            Assert.AreEqual(typeof(int), byName["rank"].ValueType);
            Assert.AreEqual(typeof(long), byName["received_seq"].ValueType);

            var unsupported = await schemaProvider.DiscoverNativeSchemaAsync("customers", Connection());
            Assert.AreEqual("NATIVE_SCHEMA_UNSUPPORTED", unsupported.ErrorCode);
            Assert.IsNull(unsupported.Result);
            var restricted = Connection();
            restricted["tables"] = "customers";
            var omitted = await schemaProvider.DiscoverNativeSchemaAsync("scalar_shape", restricted);
            Assert.AreEqual("NATIVE_SCHEMA_INVALID", omitted.ErrorCode);
            Assert.IsNull(omitted.Result);

            NativeConnectionGuard.AllowPrivateOverride = false;
            var secured = Connection();
            secured.Remove("sslMode");
            var internalHost = await reader.ListNativeDataSourcesAsync(secured);
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", internalHost.ErrorCode);
            StringAssert.Contains(internalHost.Message, "not a public address");
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
            await Execute("postgres", $"DROP DATABASE IF EXISTS {_database} WITH (FORCE)");
        }
    }
}
