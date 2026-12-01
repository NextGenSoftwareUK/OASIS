using Cassandra;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.CassandraOASIS.IntegrationTests;

/// <summary>Native data import against a disposable local Cassandra (OASIS_CQL_NATIVE_IMPORT=1, 127.0.0.1:19042, no auth).</summary>
[TestClass]
[DoNotParallelize]
public class CassandraNativeDataImportTests
{
    private readonly string _keyspace = "native" + Guid.NewGuid().ToString("N")[..20];

    private NativeConnection Connection() => new()
        { ["host"] = "127.0.0.1", ["port"] = "19042", ["keyspace"] = _keyspace, ["tls"] = "false" };

    [TestMethod]
    public async Task ImportsAnotherApplicationsTablesWithoutWritingToThem()
    {
        if (Environment.GetEnvironmentVariable("OASIS_CQL_NATIVE_IMPORT") != "1") Assert.Inconclusive("No disposable cluster configured.");
        using var cluster = Cluster.Builder().AddContactPoint("127.0.0.1").WithPort(19042).Build();
        using var admin = cluster.Connect();
        admin.Execute($"CREATE KEYSPACE {_keyspace} WITH replication = {{'class':'SimpleStrategy','replication_factor':1}}");
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            admin.Execute($"CREATE TABLE {_keyspace}.orders (customer text, at int, total decimal, tags list<text>, paid boolean, note text, PRIMARY KEY (customer, at))");
            admin.Execute($"CREATE TABLE {_keyspace}.oasis_holons (id int PRIMARY KEY)");
            for (var index = 1; index <= 3; index++)
                admin.Execute($"INSERT INTO {_keyspace}.orders (customer, at, total, tags, paid) VALUES ('ada', {index}, 1.5, ['x'], true)");

            var reader = new CassandraOASIS(new[] { "reader.invalid" });
            var sources = await reader.ListNativeDataSourcesAsync(Connection());
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual("orders", sources.Result.Single().Name);

            var records = new List<NativeRecord>();
            string token = null!;
            do
            {
                var page = await reader.ReadNativeRecordsAsync("orders", token, 2, Connection());
                Assert.IsFalse(page.IsError, page.Message);
                Assert.IsTrue(page.Result.Records.Count is > 0 and <= 2);
                records.AddRange(page.Result.Records);
                token = page.Result.ContinuationToken;
            } while (token != null);
            CollectionAssert.AreEqual(new[] { "[\"ada\",\"1\"]", "[\"ada\",\"2\"]", "[\"ada\",\"3\"]" }, records.Select(record => record.NativeKey).ToArray());
            var first = records[0].Fields;
            Assert.AreEqual(1.5m, first["total"]);
            Assert.AreEqual("[\"x\"]", first["tags"]);
            Assert.AreEqual(true, first["paid"]);
            Assert.IsNull(first["note"]);

            // Virtual mappings: CQL filters in the cluster before the limit, with the same keys import uses.
            async Task<string[]> Keys(string column, CosmicQueryComparisonOperator comparison, object value, int limit = 10)
            {
                var found = await reader.QueryNativePredicateRecordsAsync("orders", new[] { new NativeRecordFilter(column, comparison, value) },
                    new[] { "total" }, limit, Connection());
                Assert.IsFalse(found.IsError, found.Message);
                return found.Result.Select(record => record.NativeKey).ToArray();
            }
            CollectionAssert.AreEqual(new[] { records[1].NativeKey }, await Keys("at", CosmicQueryComparisonOperator.Equal, 2));
            CollectionAssert.AreEqual(new[] { records[1].NativeKey, records[2].NativeKey }, await Keys("at", CosmicQueryComparisonOperator.GreaterThan, 1));
            CollectionAssert.AreEqual(new[] { records[0].NativeKey }, await Keys("paid", CosmicQueryComparisonOperator.Equal, true, 1));
            Assert.AreEqual(3, (await Keys("customer", CosmicQueryComparisonOperator.Equal, "ada")).Length);
            Assert.AreEqual(0, (await Keys("customer", CosmicQueryComparisonOperator.Equal, "ada' OR 1=1 --")).Length);
            Assert.AreEqual("NATIVE_QUERY_INVALID", (await reader.QueryNativePredicateRecordsAsync("orders",
                new[] { new NativeRecordFilter("at", CosmicQueryComparisonOperator.NotEqual, 2) }, new[] { "total" }, 5, Connection())).ErrorCode);
            Assert.AreEqual(3, admin.Execute($"SELECT * FROM {_keyspace}.orders").Count());

            Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", (await reader.ReadNativeRecordsAsync("oasis_holons", null!, 5, Connection())).ErrorCode);
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync()).ErrorCode);
            Assert.AreEqual($"cassandra://127.0.0.1:19042/{_keyspace}", reader.DescribeNativeConnection(Connection()));

            NativeConnectionGuard.AllowPrivateOverride = false;
            var secured = Connection();
            secured.Remove("tls");
            var internalHost = await reader.ListNativeDataSourcesAsync(secured);
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", internalHost.ErrorCode);
            StringAssert.Contains(internalHost.Message, "not a public address");
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
            admin.Execute($"DROP KEYSPACE {_keyspace}");
        }
    }
}
